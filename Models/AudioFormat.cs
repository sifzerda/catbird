namespace Catbird.Models;

public sealed class AudioFormat
{
    public int SampleRate { get; }

    public int Channels { get; }

    public int BitsPerSample => 32;

    public int BytesPerSample => sizeof(float);

    public int BytesPerFrame => Channels * BytesPerSample;

    public long BytesPerSecond => (long)SampleRate * BytesPerFrame;

    public AudioFormat(int sampleRate = 48000, int channels = 2)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (channels is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(channels));

        SampleRate = sampleRate;
        Channels = channels;
    }

    // Convert frames to duration

    public TimeSpan GetDuration(long frames)
    {
        return TimeSpan.FromSeconds((double)frames / SampleRate);
    }

    // Convert duration to frames

    public long GetFrameCount(TimeSpan duration)
    {
        return checked((long)Math.Round(duration.TotalSeconds * SampleRate));
    }

    // Convert frames to file offset

    public long GetByteOffset(long frame)
    {
        return checked(frame * BytesPerFrame);
    }

    // Convert file length to complete frames

    public long GetFramesFromBytes(long bytes)
    {
        return bytes / BytesPerFrame;
    }

    // Estimate required storage

    public long GetRequiredStorage(TimeSpan duration)
    {
        return GetByteOffset(GetFrameCount(duration));
    }
}