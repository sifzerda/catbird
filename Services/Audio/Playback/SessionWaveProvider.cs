using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

public sealed class SessionWaveProvider : IWaveProvider, IDisposable
{
    private readonly object sync = new();

    private readonly FileStream stream;

    private readonly int bytesPerFrame;

    private readonly long totalFrames;

    private long startFrame;
    private long endFrame;

    private long positionFrames;

    private float volume = 1.0f;

    private bool disposed;

    public WaveFormat WaveFormat { get; }

    public long TotalFrames => totalFrames;

    public long StartFrame => startFrame;

    public long EndFrame => endFrame;

    public TimeSpan RangeStart => TimeSpan.FromSeconds((double)startFrame / SampleRate);

    public TimeSpan RangeEnd => TimeSpan.FromSeconds((double)endFrame / SampleRate);

    public TimeSpan RangeDuration => TimeSpan.FromSeconds((double)(endFrame - startFrame) / SampleRate);

    public int SampleRate => WaveFormat.SampleRate;

    public int Channels => WaveFormat.Channels;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)totalFrames / SampleRate);

    // Thread-safe source position without locking the audio stream

    public long PositionFrames => Interlocked.Read(ref positionFrames);

    public TimeSpan Position => TimeSpan.FromSeconds((double)PositionFrames / SampleRate);

    // Independent playback volume

    public float Volume
    {
        get => Volatile.Read(ref volume);

        set
        {
            float clamped = float.IsFinite(value)
                ? Math.Clamp(value, 0f, 1f)
                : 0f;

            Volatile.Write(ref volume, clamped);
        }
    }

    // Open an existing recording

    public SessionWaveProvider(RecordingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.IsRecording)
            throw new InvalidOperationException(
                "Stop recording before starting playback.");

        if (session.RequiresRecovery)
            throw new InvalidOperationException(
                "The recording requires recovery before playback.");

        if (session.Channels is not (1 or 2))
            throw new InvalidDataException(
                "Unsupported playback channel count.");

        if (session.BitsPerSample != 32)
            throw new InvalidDataException(
                "Expected 32-bit floating-point audio.");

        if (session.SampleRate <= 0)
            throw new InvalidDataException(
                "Invalid recording sample rate.");

        if (!File.Exists(session.AudioPath))
            throw new FileNotFoundException(
                "Recording audio file not found.",
                session.AudioPath);

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(
            session.SampleRate, session.Channels);

        bytesPerFrame = session.Channels * sizeof(float);

        stream = new FileStream(
            session.AudioPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            65536,
            FileOptions.SequentialScan);

        try
        {
            if (stream.Length % bytesPerFrame != 0)
                throw new InvalidDataException(
                    "Recording contains incomplete audio frames.");

            totalFrames = stream.Length / bytesPerFrame;

            if (totalFrames == 0)
                throw new InvalidDataException(
                    "The recording contains no audio.");

            startFrame = 0;
            endFrame = totalFrames;
        }
        catch
        {
            stream.Dispose();

            throw;
        }
    }

    // Supply audio to the playback device

    public int Read(Span<byte> buffer)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            long currentFrame = stream.Position / bytesPerFrame;

            long remainingFrames = endFrame - currentFrame;

            if (remainingFrames <= 0)
                return 0;

            int requestedFrames = buffer.Length / bytesPerFrame;

            int framesToRead = (int)Math.Min(
                remainingFrames, requestedFrames);

            int bytesToRead = framesToRead * bytesPerFrame;

            if (bytesToRead == 0)
                return 0;

            Span<byte> audio = buffer[..bytesToRead];

            stream.ReadExactly(audio);

            ApplyVolume(audio);

            Interlocked.Exchange(ref positionFrames, currentFrame + framesToRead);

            return bytesToRead;
        }
    }

    // Apply volume without modifying the original recording

    private void ApplyVolume(Span<byte> audio)
    {
        float gain = Volume;

        if (gain == 1.0f)
            return;

        if (gain == 0f)
        {
            audio.Clear();

            return;
        }

        Span<float> samples = MemoryMarshal.Cast<byte, float>(audio);

        for (int i = 0; i < samples.Length; i++)
            samples[i] *= gain;
    }

    // Seek to a specific recording frame

    public void Seek(long frame)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            frame = Math.Clamp(frame, startFrame, endFrame);
            stream.Position = checked(frame * bytesPerFrame);
            Interlocked.Exchange(ref positionFrames, frame);
        }
    }

    // Seek to a timestamp

    public void Seek(TimeSpan position)
    {
        long frame = (long)Math.Round(position.TotalSeconds * SampleRate);

        Seek(frame);
    }

    // Restrict playback to a selection

    public void SetPlaybackRange(long start, long end)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            start = Math.Clamp(start, 0, totalFrames);

            end = Math.Clamp(end, start, totalFrames);

            if (end <= start)
                throw new ArgumentException(
                    "The playback range must contain audio.");

            startFrame = start;
            endFrame = end;

            stream.Position = checked(startFrame * bytesPerFrame);
            Interlocked.Exchange(ref positionFrames, startFrame);
        }
    }

    // Restore full recording playback

    public void ClearPlaybackRange()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            startFrame = 0;
            endFrame = totalFrames;
        }
    }

    // Return to the beginning

    public void Rewind()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            stream.Position = checked(startFrame * bytesPerFrame);

            Interlocked.Exchange(ref positionFrames, startFrame);
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
                return;

            disposed = true;

            stream.Dispose();
        }
    }
}