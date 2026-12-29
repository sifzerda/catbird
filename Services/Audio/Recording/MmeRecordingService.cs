using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using NAudio.Wave;

namespace Catbird.Services.Audio.Recording;

public sealed class MmeRecordingService : IAudioRecordingService
{
    private readonly RecordingFormat recordingFormat;

    private readonly RecordingSampleProcessor processor = new();

    public long FramesRecorded => processor.FramesRecorded;

    public AudioLevelMeterService LevelMeter => processor.LevelMeter;

    public LiveWaveformBuffer LiveWaveform => processor.LiveWaveform;

    public RecordingPauseController PauseController { get; } = new();

    public MmeRecordingService(RecordingFormat recordingFormat)
    {
        this.recordingFormat = recordingFormat;
    }

    // Record from a Windows multimedia input device

    // Record from a Windows multimedia input device

    public async Task RecordAsync(
        AudioDeviceInfo device,
        RecordingSession session,
        AudioFileWriter writer,
        CancellationToken cancellationToken)
    {
        if (device.Host != AudioHostType.MME)
            throw new InvalidOperationException(
                "An MME recording device is required.");

        if (device.DeviceNumber is not int deviceNumber)
            throw new InvalidOperationException(
                "The recording device number is unavailable.");

        if (recordingFormat.Channels is not (1 or 2))
            throw new InvalidOperationException(
                "Only mono and stereo recording are supported.");

        if (recordingFormat.SampleRate != session.SampleRate ||
            recordingFormat.Channels != session.Channels)
        {
            throw new InvalidOperationException(
                "Recording and session formats do not match.");
        }

        if (cancellationToken.IsCancellationRequested)
            return;

        processor.Reset(session.SampleRate);

        var format = CreateWaveFormat();

        using var input = new WaveIn
        {
            DeviceNumber = deviceNumber,
            WaveFormat = format,
            BufferMilliseconds = 50,
            NumberOfBuffers = 4
        };

        var buffers = new RecordingBufferProcessor();

        writer.Diagnostics.AttachRecordingHealth(buffers.Queue);

        input.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded <= 0 || PauseController.IsPaused)
                return;

            buffers.Enqueue(
                e.Buffer.AsSpan(0, e.BytesRecorded));
        };

        input.RecordingStopped += (_, e) =>
        {
            buffers.NotifyStopped(e.Exception);
        };

        await buffers.RunAsync(
            input.StartRecording,
            input.StopRecording,
            buffer => ProcessBuffer(buffer.Memory.Span, writer),
            cancellationToken);
    }

    // Create the selected hardware recording format

    private WaveFormat CreateWaveFormat()
    {
        if (recordingFormat.IsFloat &&
            recordingFormat.BitsPerSample == 32)
        {
            return WaveFormat.CreateIeeeFloatWaveFormat(recordingFormat.SampleRate, recordingFormat.Channels);
        }

        if (!recordingFormat.IsFloat &&
            recordingFormat.BitsPerSample is 16 or 24)
        {
            return new WaveFormat(
                recordingFormat.SampleRate,
                recordingFormat.BitsPerSample,
                recordingFormat.Channels);
        }

        throw new NotSupportedException("Unsupported MME recording format.");
    }

    // Convert incoming samples into Catbird's internal format

    // Convert the valid portion of a rented recording buffer

    private void ProcessBuffer(ReadOnlySpan<byte> buffer, AudioFileWriter writer)
    {
        int bytesPerSample = recordingFormat.BitsPerSample / 8;
        int bytesPerFrame = bytesPerSample * recordingFormat.Channels;

        if (buffer.Length % bytesPerFrame != 0)
            throw new InvalidDataException("Incomplete MME audio frame received.");

        if (recordingFormat.IsFloat)
        {
            var samples = MemoryMarshal.Cast<byte, float>(buffer);

            processor.Process(samples, writer);

            return;
        }

        int sampleCount = buffer.Length / bytesPerSample;

        float[] converted = System.Buffers.ArrayPool<float>.Shared.Rent(sampleCount);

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
                    throw new NotSupportedException("Unsupported PCM bit depth.");
            }

            processor.Process(samples, writer);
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

}