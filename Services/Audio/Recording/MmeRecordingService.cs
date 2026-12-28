using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Catbird.Models;
using Catbird.Models.Audio;
using NAudio.Wave;

namespace Catbird.Services.Audio.Recording;

public sealed class MmeRecordingService : IAudioRecordingService
{
    private readonly RecordingFormat recordingFormat;

    private long framesRecorded;

    public long FramesRecorded => Interlocked.Read(ref framesRecorded);

    public AudioLevelMeterService LevelMeter { get; } = new();

    public RecordingPauseController PauseController { get; } = new();
    public LiveWaveformBuffer LiveWaveform { get; } = new();
    public MmeRecordingService(RecordingFormat recordingFormat)
    {
        this.recordingFormat = recordingFormat;
    }

    // Record from a Windows multimedia input device

    public async Task RecordAsync(
        AudioDeviceInfo device,
        RecordingSession session,
        AudioFileWriter writer,
        CancellationToken cancellationToken)
    {
        if (device.Host != AudioHostType.MME)
            throw new InvalidOperationException("An MME recording device is required.");

        if (device.DeviceNumber is not int deviceNumber)
            throw new InvalidOperationException("The recording device number is unavailable.");

        if (recordingFormat.Channels is not (1 or 2))
            throw new InvalidOperationException("Only mono and stereo recording are supported.");

        if (recordingFormat.SampleRate != session.SampleRate || recordingFormat.Channels != session.Channels)
        {
            throw new InvalidOperationException("Recording and session formats do not match.");
        }

        Interlocked.Exchange(ref framesRecorded, 0);

        LevelMeter.Reset();
        LiveWaveform.Reset(session.SampleRate);

        if (cancellationToken.IsCancellationRequested)
            return;

        var format = CreateWaveFormat();

        using var input = new WaveIn
        {
            DeviceNumber = deviceNumber,
            WaveFormat = format,
            BufferMilliseconds = 50,
            NumberOfBuffers = 4
        };

        // Limit queued audio to avoid unbounded memory growth

        var queue = Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(100)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

        var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopRequested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Exception? captureError = null;

        // Copy incoming buffers before NAudio reuses them

        input.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded <= 0)
                return;

            // Discard incoming audio while paused

            if (PauseController.IsPaused)
                return;

            if (Volatile.Read(ref captureError) != null)
                return;

            try
            {
                byte[] data = e.Buffer
                    .AsSpan(0, e.BytesRecorded)
                    .ToArray();

                if (!queue.Writer.TryWrite(data))
                {
                    Interlocked.CompareExchange(ref captureError, new IOException("Recording buffer overflow. Disk writing is too slow."), null);

                    stopRequested.TrySetResult(true);
                }
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref captureError, ex, null);

                stopRequested.TrySetResult(true);
            }
        };

        // Complete the queue when the device stops

        input.RecordingStopped += (_, e) =>
        {
            queue.Writer.TryComplete();

            stopped.TrySetResult(e.Exception);
        };

        input.StartRecording();

        using var registration = cancellationToken.Register(() => stopRequested.TrySetResult(true));

        Task writingTask = ProcessBuffersAsync(queue.Reader, writer);
        Task completed = await Task.WhenAny(stopped.Task, stopRequested.Task, writingTask);

        try
        {
            if (!stopped.Task.IsCompleted)
                input.StopRecording();

            Exception? deviceError = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await writingTask;

            if (captureError != null)
                throw captureError;

            if (deviceError != null)
                throw deviceError;

            if (!cancellationToken.IsCancellationRequested &&
                completed != stopRequested.Task)
            {
                throw new IOException("The MME recording device stopped unexpectedly.");
            }
        }
        finally
        {
            queue.Writer.TryComplete();

            // Finish pending writes before releasing the session writer

            await writingTask;
        }
    }

    // Create the selected hardware recording format

    private WaveFormat CreateWaveFormat()
    {
        if (recordingFormat.IsFloat &&
            recordingFormat.BitsPerSample == 32)
        {
            return WaveFormat.CreateIeeeFloatWaveFormat(
                recordingFormat.SampleRate,
                recordingFormat.Channels);
        }

        if (!recordingFormat.IsFloat &&
            recordingFormat.BitsPerSample is 16 or 24)
        {
            return new WaveFormat(
                recordingFormat.SampleRate,
                recordingFormat.BitsPerSample,
                recordingFormat.Channels);
        }

        throw new NotSupportedException(
            "Unsupported MME recording format.");
    }

    // Process audio outside the device callback

    private async Task ProcessBuffersAsync(
        ChannelReader<byte[]> reader,
        AudioFileWriter writer)
    {
        await foreach (byte[] buffer in reader.ReadAllAsync())
        {
            ProcessBuffer(buffer, writer);

            Interlocked.Exchange(
                ref framesRecorded, writer.FramesWritten);
        }
    }

    // Convert incoming samples into Catbird's internal format

    private void ProcessBuffer(
        byte[] buffer,
        AudioFileWriter writer)
    {
        int bytesPerSample = recordingFormat.BitsPerSample / 8;

        int bytesPerFrame =
            bytesPerSample * recordingFormat.Channels;

        if (buffer.Length % bytesPerFrame != 0)
            throw new InvalidDataException(
                "Incomplete MME audio frame received.");

        if (recordingFormat.IsFloat)
        {
            var samples = MemoryMarshal.Cast<byte, float>(
                buffer.AsSpan());

            WriteSamples(samples, writer);

            return;
        }

        int sampleCount = buffer.Length / bytesPerSample;

        float[] converted =
            System.Buffers.ArrayPool<float>.Shared.Rent(sampleCount);

        try
        {
            var samples = converted.AsSpan(0, sampleCount);

            switch (recordingFormat.BitsPerSample)
            {
                case 16:
                    ConvertPcm16(buffer, samples);
                    break;

                case 24:
                    ConvertPcm24(buffer, samples);
                    break;

                default:
                    throw new NotSupportedException(
                        "Unsupported PCM bit depth.");
            }

            WriteSamples(samples, writer);
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(converted);
        }
    }

    // Convert signed 16-bit PCM

    private static void ConvertPcm16(
        ReadOnlySpan<byte> input,
        Span<float> output)
    {
        for (int i = 0; i < output.Length; i++)
        {
            short sample = BinaryPrimitives.ReadInt16LittleEndian(
                input.Slice(i * 2, 2));

            output[i] = sample / 32768f;
        }
    }

    // Convert signed 24-bit PCM

    private static void ConvertPcm24(
        ReadOnlySpan<byte> input,
        Span<float> output)
    {
        for (int i = 0; i < output.Length; i++)
        {
            int offset = i * 3;

            int sample =
                input[offset] |
                (input[offset + 1] << 8) |
                (input[offset + 2] << 16);

            // Sign extend from 24 to 32 bits

            sample = (sample << 8) >> 8;

            output[i] = sample / 8388608f;
        }
    }

    // Update meters, write audio and generate live waveform peaks

    private void WriteSamples(
        ReadOnlySpan<float> samples,
        AudioFileWriter writer)
    {
        LevelMeter.Process(samples, recordingFormat.Channels);

        writer.Write(samples);

        LiveWaveform.Process(samples, recordingFormat.Channels);
    }
}