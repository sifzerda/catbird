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
    private int loopEnabled;

    private long completedLoops;

    private long suppliedFrames;

    private long playbackOriginFrame;
    private float volume = 1.0f;

    private bool disposed;

    public WaveFormat WaveFormat { get; }

    public long TotalFrames => totalFrames;

    // Enable continuous playback

    public bool LoopEnabled
    {
        get => Volatile.Read(ref loopEnabled) != 0;

        set => Interlocked.Exchange(
            ref loopEnabled, value ? 1 : 0);
    }

    // Completed source loop iterations

    public long CompletedLoops =>
        Interlocked.Read(ref completedLoops);

    // Total frames supplied since the most recent seek

    public long SuppliedFrames =>
        Interlocked.Read(ref suppliedFrames);

    public long PlaybackOriginFrame =>
        Interlocked.Read(ref playbackOriginFrame);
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

    // Stream audio and optionally wrap around playback boundaries

    // Stream audio and optionally wrap around playback boundaries

    public int Read(Span<byte> buffer)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            int requestedFrames = buffer.Length / bytesPerFrame;

            if (requestedFrames <= 0)
                return 0;

            int requestedBytes = requestedFrames * bytesPerFrame;

            int totalBytesRead = 0;

            while (totalBytesRead < requestedBytes)
            {
                long currentFrame = stream.Position / bytesPerFrame;

                long remainingFrames = endFrame - currentFrame;

                // End of playback range

                if (remainingFrames <= 0)
                {
                    if (!LoopEnabled || endFrame <= startFrame)
                        break;

                    stream.Position = checked(
                        startFrame * bytesPerFrame);

                    currentFrame = startFrame;

                    remainingFrames = endFrame - startFrame;

                    Interlocked.Increment(ref completedLoops);
                }

                int availableFrames =
                    (requestedBytes - totalBytesRead) / bytesPerFrame;

                int framesToRead = (int)Math.Min(
                    remainingFrames, availableFrames);

                if (framesToRead <= 0)
                    break;

                int bytesToRead = framesToRead * bytesPerFrame;

                Span<byte> destination = buffer.Slice(
                    totalBytesRead, bytesToRead);

                stream.ReadExactly(destination);

                totalBytesRead += bytesToRead;
            }

            if (totalBytesRead == 0)
                return 0;

            ApplyVolume(buffer[..totalBytesRead]);

            Interlocked.Exchange(
                ref positionFrames,
                stream.Position / bytesPerFrame);

            Interlocked.Add(
                ref suppliedFrames,
                totalBytesRead / bytesPerFrame);

            return totalBytesRead;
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

    // Reset playback counters after repositioning

    private void ResetPlaybackCounters(long frame)
    {
        Interlocked.Exchange(ref positionFrames, frame);

        Interlocked.Exchange(ref playbackOriginFrame, frame);

        Interlocked.Exchange(ref suppliedFrames, 0);

        Interlocked.Exchange(ref completedLoops, 0);
    }

    // Seek to a specific recording frame

    public void Seek(long frame)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            frame = Math.Clamp(frame, startFrame, endFrame);

            stream.Position = checked(frame * bytesPerFrame);

            ResetPlaybackCounters(frame);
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
            ResetPlaybackCounters(startFrame);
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

            ResetPlaybackCounters(startFrame);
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