using System.Collections.ObjectModel;

namespace Catbird.Models.Editing;

public sealed class AudioTimeline
{
    private readonly ReadOnlyCollection<AudioSegment> segments;

    public IReadOnlyList<AudioSegment> Segments => segments;

    public int SampleRate { get; }

    public int Channels { get; }

    public long TotalFrames { get; }

    public int SegmentCount => segments.Count;

    public bool IsEmpty => TotalFrames == 0;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)TotalFrames / SampleRate);

    public AudioTimeline(int sampleRate, int channels, IEnumerable<AudioSegment> sourceSegments)
    {
        ArgumentNullException.ThrowIfNull(sourceSegments);

        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (channels is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(channels));

        SampleRate = sampleRate;
        Channels = channels;

        var optimised = new List<AudioSegment>();

        long totalFrames = 0;

        foreach (var segment in sourceSegments)
        {
            ArgumentNullException.ThrowIfNull(segment);

            totalFrames = checked(totalFrames + segment.FrameCount);

            if (optimised.Count > 0 && optimised[^1].CanMerge(segment))
            {
                optimised[^1] = optimised[^1].Merge(segment);
            }
            else
            {
                optimised.Add(segment);
            }
        }

        segments = optimised.AsReadOnly();

        TotalFrames = totalFrames;
    }

    // Create an unedited timeline from an original recording

    public static AudioTimeline FromRecording(
        Guid sourceId,
        long frameCount,
        int sampleRate,
        int channels)
    {
        if (frameCount < 0)
            throw new ArgumentOutOfRangeException(nameof(frameCount));

        if (frameCount == 0)
            return Empty(sampleRate, channels);

        return new AudioTimeline(
            sampleRate,
            channels,
            [new AudioSegment(sourceId, 0, frameCount)]);
    }

    // Create an empty timeline

    public static AudioTimeline Empty(int sampleRate, int channels)
    {
        return new AudioTimeline(
            sampleRate,
            channels,
            Array.Empty<AudioSegment>());
    }

    // Extract a region without copying audio samples

    public AudioTimeline Slice(AudioEditRange range)
    {
        ValidateRange(range);

        if (range.IsEmpty)
            return Empty(SampleRate, Channels);

        var result = new List<AudioSegment>();

        long position = 0;

        foreach (var segment in segments)
        {
            long segmentEnd = position + segment.FrameCount;

            if (segmentEnd <= range.StartFrame)
            {
                position = segmentEnd;

                continue;
            }

            if (position >= range.EndFrame)
                break;

            long start = Math.Max(position, range.StartFrame);
            long end = Math.Min(segmentEnd, range.EndFrame);

            if (end > start)
            {
                result.Add(segment.Slice(start - position, end - start));
            }

            position = segmentEnd;
        }

        return new AudioTimeline(SampleRate, Channels, result);
    }

    // Replace a selected region with another timeline

    public AudioTimeline Replace(AudioEditRange range, AudioTimeline replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);

        ValidateRange(range);

        if (replacement.SampleRate != SampleRate ||
            replacement.Channels != Channels)
        {
            throw new InvalidOperationException("Audio formats must match before editing.");
        }

        var before = Slice(new AudioEditRange(0, range.StartFrame));

        var after = Slice(new AudioEditRange(range.EndFrame, TotalFrames));

        return new AudioTimeline(
            SampleRate,
            Channels,
            before.Segments
                .Concat(replacement.Segments)
                .Concat(after.Segments));
    }

    // Check that a selection fits inside this timeline

    public void ValidateRange(AudioEditRange range)
    {
        if (range.EndFrame > TotalFrames)
            throw new ArgumentOutOfRangeException(nameof(range), "Selection exceeds the recording duration.");
    }
}