namespace Catbird.Models;

public sealed class WaveformData
{
    public float[] LeftChannel { get; }

    public float[] RightChannel { get; }

    public int SampleRate { get; }

    public long TotalFrames { get; }

    public long FirstFrame { get; }

    public int FramesPerPeak { get; }

    public int PeakCount => LeftChannel.Length;
    public double MaximumAmplitude { get; }

    public double DurationSeconds => (double)TotalFrames / SampleRate;

    public TimeSpan Duration => TimeSpan.FromSeconds(DurationSeconds);

    public WaveformData(
        float[] leftChannel,
        float[] rightChannel,
        int sampleRate,
        long totalFrames,
        long firstFrame = 0,
        int framesPerPeak = 0)
    {
        ArgumentNullException.ThrowIfNull(leftChannel);
        ArgumentNullException.ThrowIfNull(rightChannel);

        if (leftChannel.Length != rightChannel.Length)
            throw new ArgumentException("Channel lengths must match.");

        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (totalFrames < 0)
            throw new ArgumentOutOfRangeException(nameof(totalFrames));

        LeftChannel = leftChannel;
        RightChannel = rightChannel;

        SampleRate = sampleRate;
        TotalFrames = totalFrames;

        FirstFrame = firstFrame;
        FramesPerPeak = framesPerPeak;

        MaximumAmplitude = Math.Max(CalculatePeak(LeftChannel), CalculatePeak(RightChannel));
    }

    // Find the largest absolute amplitude in cached waveform data

    private static double CalculatePeak(float[] samples)
    {
        float peak = 0;

        foreach (float sample in samples)
        {
            if (!float.IsFinite(sample))
                continue;

            peak = Math.Max(peak, Math.Abs(sample));
        }

        return peak;
    }
}