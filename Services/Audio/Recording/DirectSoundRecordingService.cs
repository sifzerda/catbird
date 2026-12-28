using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;

namespace Catbird.Services.Audio.Recording;

public sealed class DirectSoundRecordingService(RecordingFormat format) : IAudioRecordingService
{
    private readonly RecordingSampleProcessor processor = new();
    public long FramesRecorded => processor.FramesRecorded;
    public AudioLevelMeterService LevelMeter => processor.LevelMeter;
    public LiveWaveformBuffer LiveWaveform => processor.LiveWaveform;
    public RecordingPauseController PauseController { get; } = new();

    public static int Available(int offset, int read, int size, int stride)
    {
        if (stride is not (2 or 4) || size <= 0 || size % stride != 0 || offset < 0 ||
            offset >= size || offset % stride != 0 || read < 0 || read >= size)
            throw new InvalidDataException("Invalid DirectSound recording cursor.");
        int aligned = read - read % stride;
        return aligned >= offset ? aligned - offset : size - offset + aligned;
    }

    public static void Decode(ReadOnlySpan<byte> data, Span<float> destination)
    {
        if (data.Length % 2 != 0 || destination.Length != data.Length / 2)
            throw new InvalidDataException("Incomplete DirectSound samples.");
        var samples = MemoryMarshal.Cast<byte, short>(data);
        for (int i = 0; i < samples.Length; i++) destination[i] = samples[i] / 32768f;
    }

    public async Task RecordAsync(AudioDeviceInfo device, RecordingSession session, AudioFileWriter writer,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return;
        if (session.SampleRate != format.SampleRate || session.Channels != format.Channels)
            throw new InvalidOperationException("DirectSound format does not match the session.");
        processor.Reset(format.SampleRate);
        var buffers = new RecordingBufferProcessor();
        writer.Diagnostics.AttachRecordingHealth(buffers.Queue);
        using var stop = new ManualResetEventSlim();
        var samples = new float[format.SampleRate * format.Channels * 2];
        void Capture()
        {
            Exception? error = null;
            try { DirectSoundInput.WithBuffer(device, format, (ring, size) => Pump(ring, size, stop, buffers)); }
            catch (Exception ex) { error = ex; }
            finally { buffers.NotifyStopped(error); }
        }
        var thread = new Thread(Capture) { IsBackground = true, Name = "Catbird DirectSound input" };
        try
        {
            await buffers.RunAsync(thread.Start, stop.Set, buffer =>
            {
                var floats = samples.AsSpan(0, buffer.Memory.Length / 2);
                Decode(buffer.Memory.Span, floats);
                processor.Process(floats, writer);
            }, cancellationToken);
        }
        finally
        {
            stop.Set();
            if (thread.IsAlive) thread.Join(1000);
        }
    }

    private void Pump(DirectSoundInput.IRing ring, int size, ManualResetEventSlim stop, RecordingBufferProcessor buffers)
    {
        byte[] scratch = new byte[size];
        int stride = format.Channels * 2;
        int offset = 0;
        bool paused = PauseController.IsPaused;
        if (stop.IsSet) return;
        ring.Start(1);
        var clock = Stopwatch.StartNew();
        long lastProgress = 0;
        try
        {
            while (true)
            {
                bool ending = stop.Wait(15);
                ring.GetStatus(out int status);
                if ((status & 1) == 0) throw new IOException("DirectSound input stopped.");
                ring.GetCurrentPosition(out _, out int read);
                long now = clock.ElapsedMilliseconds;
                if (now - lastProgress >= 1800)
                    throw new IOException("DirectSound input stalled or overran its two-second buffer.");
                int count = Available(offset, read, size, stride);
                if (count > 0)
                {
                    lastProgress = now;
                    bool hold = PauseController.IsPaused;
                    if (!hold && !paused)
                    {
                        ring.Lock(offset, count, out var first, out int a, out var second, out int b, 0);
                        try
                        {
                            if (a < 0 || a > count || b != count - a) throw new IOException("Invalid capture block.");
                            if (a > 0) Marshal.Copy(first, scratch, 0, a);
                            if (b > 0) Marshal.Copy(second, scratch, a, b);
                        }
                        finally { ring.Unlock(first, a, second, b); }
                        buffers.Enqueue(scratch.AsSpan(0, count));
                    }
                    paused = hold;
                    offset = (offset + count) % size;
                }
                if (ending) break;
            }
        }
        finally { ring.Stop(); }
    }
}
