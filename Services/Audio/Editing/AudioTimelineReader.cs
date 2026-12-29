using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

public sealed class AudioTimelineReader : IDisposable
{
    private readonly AudioTimeline timeline;

    private readonly Dictionary<Guid, FileStream> sources = new();

    private readonly long[] segmentStarts;

    private readonly int bytesPerFrame;

    private long position;

    private int segmentIndex;
    private Guid cachedSourceId;
    private FileStream? cachedStream;

    private bool disposed;

    public int SampleRate => timeline.SampleRate;

    public int Channels => timeline.Channels;

    public long TotalFrames => timeline.TotalFrames;

    public long PositionFrames => position;

    public TimeSpan Duration => timeline.Duration;

    public bool EndOfStream => position >= TotalFrames;

    public AudioTimelineReader(
        AudioTimeline timeline,
        Func<Guid, string> resolveSourcePath)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        ArgumentNullException.ThrowIfNull(resolveSourcePath);

        this.timeline = timeline;

        bytesPerFrame = timeline.Channels * sizeof(float);

        segmentStarts = new long[timeline.SegmentCount];

        long currentFrame = 0;

        try
        {
            for (int i = 0; i < timeline.SegmentCount; i++)
            {
                var segment = timeline.Segments[i];

                segmentStarts[i] = currentFrame;

                currentFrame = checked(
                    currentFrame + segment.FrameCount);

                if (!sources.TryGetValue(segment.SourceId, out var stream))
                {
                    string path = resolveSourcePath(segment.SourceId);

                    if (string.IsNullOrWhiteSpace(path))
                        throw new InvalidDataException(
                            "Audio source path is missing.");

                    stream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        65536,
                        FileOptions.RandomAccess);

                    sources.Add(segment.SourceId, stream);
                }

                if (stream.Length % bytesPerFrame != 0)
                    throw new InvalidDataException(
                        "Audio source contains incomplete frames.");

                long availableFrames =
                    stream.Length / bytesPerFrame;

                if (segment.EndFrame > availableFrames)
                    throw new InvalidDataException(
                        "An editing segment exceeds its original audio source.");
            }
        }
        catch
        {
            Dispose();

            throw;
        }
    }

    // Read interleaved floating-point samples

    public int Read(Span<float> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (destination.IsEmpty || EndOfStream)
            return 0;

        if (destination.Length % Channels != 0)
            throw new ArgumentException(
                "The destination must contain complete audio frames.",
                nameof(destination));

        int totalSamplesRead = 0;

        while (totalSamplesRead < destination.Length &&
               position < TotalFrames)
        {
            if (segmentIndex >= timeline.SegmentCount)
                break;

            AudioSegment segment = timeline.Segments[segmentIndex];

            long segmentStart = segmentStarts[segmentIndex];

            long localFrame = position - segmentStart;

            long remainingFrames =
                segment.FrameCount - localFrame;

            if (remainingFrames <= 0)
            {
                segmentIndex++;

                continue;
            }

            int requestedFrames =
                (destination.Length - totalSamplesRead) / Channels;

            int framesToRead = (int)Math.Min(
                remainingFrames, requestedFrames);

            int samplesToRead = framesToRead * Channels;

            Span<float> output = destination.Slice(
                totalSamplesRead, samplesToRead);

            ReadSegment(segment, localFrame, output);

            position += framesToRead;

            totalSamplesRead += samplesToRead;

            if (localFrame + framesToRead >= segment.FrameCount)
                segmentIndex++;
        }

        return totalSamplesRead;
    }

    // Read bytes for playback providers

    public int ReadBytes(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        int completeBytes =
            destination.Length / bytesPerFrame * bytesPerFrame;

        if (completeBytes == 0)
            return 0;

        Span<float> samples = MemoryMarshal.Cast<byte, float>(
            destination[..completeBytes]);

        return Read(samples) * sizeof(float);
    }

    // Resolve the original audio location and apply editing gain

    private void ReadSegment(
        AudioSegment segment,
        long localFrame,
        Span<float> output)
    {
        if (segment.IsSilent)
        {
            output.Clear();

            return;
        }

        // Adjacent edits often share the same backing recording.
        if (cachedStream is null || cachedSourceId != segment.SourceId)
        {
            cachedStream = sources[segment.SourceId];
            cachedSourceId = segment.SourceId;
        }
        FileStream stream = cachedStream;

        long sourceFrame = checked(
            segment.StartFrame + localFrame);

        long byteOffset = checked(
            sourceFrame * bytesPerFrame);

        if (stream.Position != byteOffset)
            stream.Position = byteOffset;

        stream.ReadExactly(
            MemoryMarshal.AsBytes(output));

        if (!segment.HasGain)
            return;

        double gain = segment.Gain;

        for (int i = 0; i < output.Length; i++)
        {
            double amplified = output[i] * gain;

            if (!double.IsFinite(amplified) ||
                Math.Abs(amplified) > float.MaxValue)
            {
                throw new InvalidDataException(
                    "Audio gain produced an invalid sample.");
            }

            output[i] = (float)amplified;
        }
    }

    // Resolve local seeks directly and binary-search distant edits.

    public void Seek(long frame)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        position = Math.Clamp(frame, 0, TotalFrames);

        if (position == TotalFrames)
        {
            segmentIndex = timeline.SegmentCount;

            return;
        }

        if (position == 0)
        {
            segmentIndex = 0;
            return;
        }

        if (segmentIndex < segmentStarts.Length &&
            position >= segmentStarts[segmentIndex] &&
            (segmentIndex == segmentStarts.Length - 1 || position < segmentStarts[segmentIndex + 1]))
            return;

        int index = Array.BinarySearch(segmentStarts, position);

        segmentIndex = index >= 0
            ? index
            : ~index - 1;
    }

    public void Seek(TimeSpan time)
    {
        long frame = checked((long)Math.Round(time.TotalSeconds * SampleRate));

        Seek(frame);
    }

    public void Rewind()
    {
        Seek(0);
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        foreach (var stream in sources.Values)
            stream.Dispose();

        cachedStream = null;
        sources.Clear();
    }
}