using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Recording;

public sealed class WasapiRecordingService : IAudioRecordingService
{
    private readonly RecordingSampleProcessor processor = new();

    public long FramesRecorded => processor.FramesRecorded;

    public AudioLevelMeterService LevelMeter => processor.LevelMeter;

    public LiveWaveformBuffer LiveWaveform => processor.LiveWaveform;

    public RecordingPauseController PauseController { get; } = new();

    // Start a WASAPI recording

    public async Task RecordAsync(AudioDeviceInfo device, RecordingSession session, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        if (device.Host != AudioHostType.Wasapi)
            throw new InvalidOperationException("A Windows WASAPI recording device is required.");

        if (session.Channels is not (1 or 2))
            throw new InvalidOperationException("Only mono and stereo recording are supported.");

        if (cancellationToken.IsCancellationRequested)
            return;

        processor.Reset(session.SampleRate);

        using var enumerator = new MMDeviceEnumerator();
        using var endpoint = enumerator.GetDevice(device.Id);

        var format = WaveFormat.CreateIeeeFloatWaveFormat(session.SampleRate, session.Channels);

        if (device.IsLoopback)
        {
            await RecordLoopbackAsync(endpoint, format, writer, cancellationToken);
        }
        else
        {
            await RecordInputAsync(endpoint, format, writer, cancellationToken);
        }
    }

    // Record speakers or headphones through loopback

    private async Task RecordLoopbackAsync(MMDevice endpoint, WaveFormat format, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        await using var silencePlayer = new WasapiPlayerBuilder()
            .WithDevice(endpoint)
            .Build();

        var silence = new BufferedWaveProvider(format)
        {
            ReadFully = true
        };

        silencePlayer.Init(silence);

        await using var recorder = new WasapiRecorderBuilder()
            .WithDevice(endpoint)
            .WithLoopbackCapture()
            .WithFormat(format)
            .Build();

        silencePlayer.Play();

        try
        {
            await CaptureAsync(recorder, writer, cancellationToken);
        }
        finally
        {
            silencePlayer.Stop();
        }
    }

    // Record microphone or Stereo Mix

    private async Task RecordInputAsync(MMDevice endpoint, WaveFormat format, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        await using var recorder = new WasapiRecorderBuilder()
            .WithDevice(endpoint)
            .WithFormat(format)
            .Build();

        await CaptureAsync(recorder, writer, cancellationToken);
    }

    // Capture audio through a bounded recording queue

    private async Task CaptureAsync(WasapiRecorder recorder, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        var buffers = new RecordingBufferProcessor();
        var continuity = new RecordingContinuityMonitor();

        writer.Diagnostics.AttachRecordingHealth(buffers.Queue, continuity);

        int bytesPerFrame = writer.Format.BytesPerFrame;

        // Windows AUDCLNT_BUFFERFLAGS values

        const int discontinuityFlag = 0x1;
        const int timestampErrorFlag = 0x4;

        recorder.DataAvailable +=
            (data, flags, devicePosition, qpcPosition) =>
            {
                if (PauseController.IsPaused)
                {
                    continuity.ResetPosition();

                    return;
                }

                if (data.IsEmpty)
                    return;

                if (data.Length % bytesPerFrame != 0)
                {
                    buffers.Fail(new InvalidDataException("Incomplete WASAPI audio frame received."));

                    return;
                }

                int frameCount = data.Length / bytesPerFrame;

                int packetFlags = (int)flags;

                continuity.Inspect(devicePosition, frameCount, (packetFlags & discontinuityFlag) != 0, (packetFlags & timestampErrorFlag) != 0);

                buffers.Enqueue(data);
            };

        recorder.RecordingStopped += (_, e) =>
        {
            buffers.NotifyStopped(e.Exception);
        };

        await buffers.RunAsync(
            recorder.StartRecording,
            recorder.StopRecording,
            buffer => WriteAudio(buffer.Memory, writer),
            cancellationToken);
    }

    // Convert queued bytes into floating-point samples

    private void WriteAudio(ReadOnlyMemory<byte> data, AudioFileWriter writer)
    {
        if (data.IsEmpty)
            return;

        if (data.Length % writer.Format.BytesPerFrame != 0)
            throw new InvalidDataException("Incomplete audio frame received.");

        var samples = MemoryMarshal.Cast<byte, float>(data.Span);

        processor.Process(samples, writer);
    }
}