using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

public sealed class SessionWaveProvider : IWaveProvider, IDisposable
{
    private readonly object sync = new();

    private readonly AudioTimelineReader reader;

    private readonly int bytesPerFrame;

    private long startFrame;
    private long endFrame;

    private long positionFrames;

    private long completedLoops;
    private long suppliedFrames;
    private long playbackOriginFrame;

    private int loopEnabled;

    private float volume = 1.0f;

    private bool disposed;

    public AudioLevelMeterService OutputMeter { get; } = new();

    public WaveFormat WaveFormat { get; }

    public long TotalFrames => reader.TotalFrames;

    public long StartFrame => startFrame;

    public long EndFrame => endFrame;

    public int SampleRate => reader.SampleRate;

    public int Channels => reader.Channels;

    public TimeSpan Duration => reader.Duration;

    public TimeSpan RangeStart =>
        TimeSpan.FromSeconds((double)startFrame / SampleRate);

    public TimeSpan RangeEnd =>
        TimeSpan.FromSeconds((double)endFrame / SampleRate);

    public TimeSpan RangeDuration =>
        TimeSpan.FromSeconds((double)(endFrame - startFrame) / SampleRate);

    public long PositionFrames =>
        Interlocked.Read(ref positionFrames);

    public long CompletedLoops =>
        Interlocked.Read(ref completedLoops);

    public long SuppliedFrames =>
        Interlocked.Read(ref suppliedFrames);

    public long PlaybackOriginFrame =>
        Interlocked.Read(ref playbackOriginFrame);

    public TimeSpan Position =>
        TimeSpan.FromSeconds((double)PositionFrames / SampleRate);

    public bool LoopEnabled
    {
        get => Volatile.Read(ref loopEnabled) != 0;

        set => Interlocked.Exchange(
            ref loopEnabled, value ? 1 : 0);
    }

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

    // Original recording playback

    public SessionWaveProvider(RecordingSession session)
        : this(session, null)
    {
    }

    // Editing-aware recording playback

    public SessionWaveProvider(
        RecordingSession session,
        AudioTimeline? timeline)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.IsRecording)
            throw new InvalidOperationException(
                "Stop recording before starting playback.");

        if (session.RequiresRecovery)
            throw new InvalidOperationException(
                "The recording requires recovery before playback.");

        if (session.BitsPerSample != 32)
            throw new InvalidDataException(
                "Expected 32-bit floating-point audio.");

        if (session.Channels is not (1 or 2))
            throw new InvalidDataException(
                "Unsupported channel count.");

        if (session.SampleRate <= 0)
            throw new InvalidDataException(
                "Invalid recording sample rate.");

        if (!File.Exists(session.AudioPath))
            throw new FileNotFoundException(
                "Recording audio file not found.",
                session.AudioPath);

        bytesPerFrame = session.Channels * sizeof(float);

        long fileSize = new FileInfo(session.AudioPath).Length;

        if (fileSize % bytesPerFrame != 0)
            throw new InvalidDataException(
                "Recording contains incomplete audio frames.");

        long originalFrames = fileSize / bytesPerFrame;

        timeline ??= AudioTimeline.FromRecording(
            session.Id,
            originalFrames,
            session.SampleRate,
            session.Channels);

        if (timeline.SampleRate != session.SampleRate ||
            timeline.Channels != session.Channels)
        {
            throw new InvalidDataException(
                "The editing timeline has an incompatible audio format.");
        }

        if (timeline.IsEmpty)
            throw new InvalidDataException(
                "The recording contains no audio.");

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(
            timeline.SampleRate, timeline.Channels);

        reader = new AudioTimelineReader(
            timeline,
            sourceId => ClipFiles.Resolve(session.AudioPath, session.Id, sourceId));

        startFrame = 0;

        endFrame = reader.TotalFrames;
    }

    // Stream edited audio into the playback device

    public int Read(Span<byte> buffer)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            int requestedBytes =
                buffer.Length / bytesPerFrame * bytesPerFrame;

            if (requestedBytes <= 0)
                return 0;

            int totalBytesRead = 0;

            while (totalBytesRead < requestedBytes)
            {
                long remainingFrames =
                    endFrame - reader.PositionFrames;

                if (remainingFrames <= 0)
                {
                    if (!LoopEnabled || endFrame <= startFrame)
                        break;

                    reader.Seek(startFrame);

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

                int bytesRead = reader.ReadBytes(destination);

                if (bytesRead != bytesToRead)
                    throw new EndOfStreamException(
                        "The editing timeline ended unexpectedly.");

                totalBytesRead += bytesRead;
            }

            if (totalBytesRead == 0)
                return 0;

            ApplyVolume(buffer[..totalBytesRead]);

            Interlocked.Exchange(
                ref positionFrames, reader.PositionFrames);

            Interlocked.Add(
                ref suppliedFrames, totalBytesRead / bytesPerFrame);

            return totalBytesRead;
        }
    }

    // Measure only the frames actually supplied, after timeline edits and output gain.
    private void ApplyVolume(Span<byte> audio)
    {
        float gain = Volume;
        if (gain == 0f)
        {
            audio.Clear();
            return;
        }

        Span<float> samples = MemoryMarshal.Cast<byte, float>(audio);
        float left = 0, right = 0;
        int stride = Channels;
        for (int i = 0; i < samples.Length; i += stride)
        {
            float l = samples[i] * gain;
            if (gain != 1f) samples[i] = l;
            if (float.IsFinite(l)) left = Math.Max(left, Math.Abs(l));
            if (stride == 1) continue;
            float r = samples[i + 1] * gain;
            if (gain != 1f) samples[i + 1] = r;
            if (float.IsFinite(r)) right = Math.Max(right, Math.Abs(r));
        }
        OutputMeter.Update(left, stride == 1 ? left : right);
    }

    private void ResetPlaybackCounters(long frame)
    {
        OutputMeter.Reset();
        Interlocked.Exchange(ref positionFrames, frame);

        Interlocked.Exchange(ref playbackOriginFrame, frame);

        Interlocked.Exchange(ref suppliedFrames, 0);

        Interlocked.Exchange(ref completedLoops, 0);
    }

    // Reposition the editing timeline

    public void Seek(long frame)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            frame = Math.Clamp(frame, startFrame, endFrame);

            reader.Seek(frame);

            ResetPlaybackCounters(frame);
        }
    }

    public void Seek(TimeSpan position)
    {
        long frame = checked((long)Math.Round(
            position.TotalSeconds * SampleRate));

        Seek(frame);
    }

    // Configure selection playback

    public void SetPlaybackRange(long start, long end)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            start = Math.Clamp(start, 0, TotalFrames);

            end = Math.Clamp(end, start, TotalFrames);

            if (end <= start)
                throw new ArgumentException(
                    "The playback range must contain audio.");

            startFrame = start;

            endFrame = end;

            reader.Seek(startFrame);

            ResetPlaybackCounters(startFrame);
        }
    }

    public void ClearPlaybackRange()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            startFrame = 0;

            endFrame = TotalFrames;
        }
    }

    public void Rewind()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            reader.Seek(startFrame);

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

            reader.Dispose();
        }
    }
}
