namespace Catbird.Models;

public sealed class AudioBuffer
{
    public float[] LeftChannel { get; }

    public float[] RightChannel { get; }

    public int SampleRate { get; }

    public int FrameCount => LeftChannel.Length;

    public double DurationSeconds => (double)FrameCount / SampleRate;

    public TimeSpan Duration => TimeSpan.FromSeconds(DurationSeconds);

    public AudioBuffer(float[] leftChannel, float[] rightChannel, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(leftChannel);
        ArgumentNullException.ThrowIfNull(rightChannel);

        if (leftChannel.Length != rightChannel.Length)
            throw new ArgumentException("Channel lengths must match.");

        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        LeftChannel = leftChannel;
        RightChannel = rightChannel;
        SampleRate = sampleRate;
    }
}