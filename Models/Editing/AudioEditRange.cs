namespace Catbird.Models.Editing;

public readonly record struct AudioEditRange
{
    public long StartFrame { get; }

    public long EndFrame { get; }

    public long FrameCount => EndFrame - StartFrame;

    public bool IsEmpty => StartFrame == EndFrame;

    public AudioEditRange(long startFrame, long endFrame)
    {
        if (startFrame < 0)
            throw new ArgumentOutOfRangeException(nameof(startFrame));

        if (endFrame < startFrame)
            throw new ArgumentOutOfRangeException(nameof(endFrame));

        StartFrame = startFrame;

        EndFrame = endFrame;
    }

    // Convert a time selection to exact frame boundaries

    public static AudioEditRange FromTime(TimeSpan start, TimeSpan end, int sampleRate, long totalFrames)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (totalFrames < 0)
            throw new ArgumentOutOfRangeException(nameof(totalFrames));

        long first = checked((long)Math.Round(start.TotalSeconds * sampleRate));
        long last = checked((long)Math.Round(end.TotalSeconds * sampleRate));

        first = Math.Clamp(first, 0, totalFrames);
        last = Math.Clamp(last, 0, totalFrames);

        return new AudioEditRange(Math.Min(first, last), Math.Max(first, last));
    }

    // Select the complete recording

    public static AudioEditRange Full(long totalFrames)
    {
        return new AudioEditRange(0, totalFrames);
    }

    // Determine whether a frame belongs to this range

    public bool Contains(long frame)
    {
        return frame >= StartFrame && frame < EndFrame;
    }

    public TimeSpan GetDuration(int sampleRate)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        return TimeSpan.FromSeconds((double)FrameCount / sampleRate);
    }
}