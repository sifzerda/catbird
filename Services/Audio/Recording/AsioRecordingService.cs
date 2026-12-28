using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;
using NAudio.Wave;

namespace Catbird.Services.Audio.Recording;

public sealed class AsioRecordingService(RecordingFormat format) : IAudioRecordingService
{
    private readonly RecordingSampleProcessor processor = new();
    public long FramesRecorded => processor.FramesRecorded;
    public AudioLevelMeterService LevelMeter => processor.LevelMeter;
    public LiveWaveformBuffer LiveWaveform => processor.LiveWaveform;
    public RecordingPauseController PauseController { get; } = new();

    public static void Interleave(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> output)
    {
        if (left.Length != right.Length || output.Length != left.Length * 2)
            throw new InvalidDataException("ASIO stereo buffer lengths disagree.");
        for (int i = 0; i < left.Length; i++)
        {
            output[2 * i] = left[i];
            output[2 * i + 1] = right[i];
        }
    }

    public async Task RecordAsync(AudioDeviceInfo device, RecordingSession session, AudioFileWriter writer,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return;
        if (device.Host != AudioHostType.Asio || !device.IsInput ||
            session.SampleRate != format.SampleRate || session.Channels != format.Channels)
            throw new InvalidOperationException("Select an ASIO input matching the recording format.");

        using var driver = AsioDevice.Open(device.Id);
        var channels = AsioInputs.Map(format, driver.Capabilities.NbInputChannels, driver.CurrentSampleRate);
        driver.InitRecording(new AsioRecordingOptions { InputChannels = channels, SampleRate = format.SampleRate });
        if (driver.FramesPerBuffer <= 0 || driver.CurrentSampleRate != format.SampleRate)
            throw new InvalidOperationException("ASIO buffer or sample rate changed. Refresh audio devices.");

        var buffers = new RecordingBufferProcessor();
        writer.Diagnostics.AttachRecordingHealth(buffers.Queue);
        processor.Reset(format.SampleRate);
        var scratch = new float[checked(driver.FramesPerBuffer * format.Channels)];

        driver.AudioCaptured += (_, e) =>
        {
            if (PauseController.IsPaused || e.Frames == 0) return;
            try
            {
                if (e.ChannelCount != format.Channels || e.Frames > scratch.Length / format.Channels)
                    throw new InvalidDataException("ASIO buffer configuration changed during capture.");
                var first = e.GetChannel(0);
                if (format.Channels == 1)
                {
                    buffers.Enqueue(MemoryMarshal.AsBytes(first));
                    return;
                }
                var data = scratch.AsSpan(0, e.Frames * 2);
                Interleave(first, e.GetChannel(1), data);
                buffers.Enqueue(MemoryMarshal.AsBytes(data));
            }
            catch (Exception ex) { buffers.Fail(ex); }
        };
        driver.DriverResetRequest += (_, _) =>
            buffers.Fail(new IOException("ASIO driver requested a reset. Refresh audio devices before restarting."));
        driver.Stopped += (_, e) => buffers.NotifyStopped(e.Exception);
        await buffers.RunAsync(driver.Start, driver.Stop,
            block => processor.Process(MemoryMarshal.Cast<byte, float>(block.Memory.Span), writer),
            cancellationToken);
    }
}
