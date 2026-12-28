using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Recording;

public sealed class WasapiRecordingService : IAudioRecordingService
{
    private long framesRecorded;
    public AudioLevelMeterService LevelMeter { get; } = new();
    public RecordingPauseController PauseController { get; } = new();
    public LiveWaveformBuffer LiveWaveform { get; } = new();

    public long FramesRecorded => Interlocked.Read(ref framesRecorded);

    // Record from a WASAPI input or loopback device

    public async Task RecordAsync(AudioDeviceInfo device, RecordingSession session, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        if (device.Host != AudioHostType.Wasapi)
            throw new InvalidOperationException("A Windows WASAPI recording device is required.");

        if (session.Channels is not (1 or 2))
            throw new InvalidOperationException("Only mono and stereo recording are supported.");

        Interlocked.Exchange(ref framesRecorded, 0);
        LevelMeter.Reset();
        LiveWaveform.Reset(session.SampleRate);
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

    // Record system audio

    private async Task RecordLoopbackAsync(MMDevice endpoint, WaveFormat format, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        // Preserve silent passages between sounds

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

    // Record microphone, Stereo Mix or other capture inputs

    private async Task RecordInputAsync(MMDevice endpoint, WaveFormat format, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        await using var recorder = new WasapiRecorderBuilder()
            .WithDevice(endpoint)
            .WithFormat(format)
            .Build();

        await CaptureAsync(recorder, writer, cancellationToken);
    }

    // Shared audio capture pipeline

    private async Task CaptureAsync(WasapiRecorder recorder, AudioFileWriter writer, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var buffer in recorder.CaptureAsync(cancellationToken))
            {
                // Keep the audio device active while paused

                if (PauseController.IsPaused)
                    continue;

                WriteAudio(buffer.Data, writer);

                Interlocked.Exchange(ref framesRecorded, writer.FramesWritten);
            }

            if (!cancellationToken.IsCancellationRequested)
            {
                throw new IOException("The recording device stopped unexpectedly.");
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Recording stopped normally.
        }
    }

    // Write interleaved floating-point audio, Measure and write interleaved floating-point audio
    private void WriteAudio(ReadOnlyMemory<byte> data, AudioFileWriter writer)
    {
        if (data.IsEmpty)
            return;

        if (data.Length % writer.Format.BytesPerFrame != 0)
        {
            throw new InvalidDataException("Incomplete audio frame received.");
        }

        var samples = MemoryMarshal.Cast<byte, float>(data.Span);

        LevelMeter.Process(samples, writer.Format.Channels);

        writer.Write(samples);

        LiveWaveform.Process(samples, writer.Format.Channels);
    }
}