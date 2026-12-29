namespace Catbird.Models.Editing;

public sealed record AudioSegment
{
    public Guid SourceId { get; }
    public long StartFrame { get; }
    public long FrameCount { get; }
    public double Gain { get; }
    public long EndFrame => checked(StartFrame + FrameCount);

    public double GainDb => Gain > 0 ? 20.0 * Math.Log10(Gain) : double.NegativeInfinity;

    public bool IsSilent => Gain == 0;

    public bool HasGain => Gain != 1.0;

    public AudioSegment(Guid sourceId, long startFrame, long frameCount, double gain = 1.0)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A valid audio source ID is required.",
                nameof(sourceId));

        if (startFrame < 0)
            throw new ArgumentOutOfRangeException(nameof(startFrame));

        if (frameCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(frameCount));

        if (!double.IsFinite(gain) || gain < 0)
            throw new ArgumentOutOfRangeException(nameof(gain));

        _ = checked(startFrame + frameCount);

        SourceId = sourceId;

        StartFrame = startFrame;

        FrameCount = frameCount;

        Gain = gain;
    }

    // Create a segment containing part of this segment

    public AudioSegment Slice(long offset, long length)
    {
        if (offset < 0 || offset >= FrameCount)
            throw new ArgumentOutOfRangeException(nameof(offset));

        if (length <= 0 || length > FrameCount - offset)
            throw new ArgumentOutOfRangeException(nameof(length));

        return new AudioSegment(
            SourceId,
            checked(StartFrame + offset),
            length,
            Gain);
    }

    // Apply a linear gain multiplier

    public AudioSegment ApplyGain(double multiplier)
    {
        if (!double.IsFinite(multiplier) || multiplier < 0)
            throw new ArgumentOutOfRangeException(nameof(multiplier));

        return new AudioSegment(
            SourceId,
            StartFrame,
            FrameCount,
            Gain * multiplier);
    }

    // Determine whether adjacent segments can be combined

    public bool CanMerge(AudioSegment next)
    {
        return SourceId == next.SourceId &&
               EndFrame == next.StartFrame &&
               Gain == next.Gain;
    }

    // Combine adjacent compatible segments

    public AudioSegment Merge(AudioSegment next)
    {
        if (!CanMerge(next))
            throw new InvalidOperationException("Audio segments are not compatible.");

        return new AudioSegment(
            SourceId,
            StartFrame,
            checked(FrameCount + next.FrameCount),
            Gain);
    }
}