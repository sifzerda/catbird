namespace Catbird.Services.Audio;

public sealed class AudioLevelMeterService
{
    private readonly object sync = new();

    private float leftPeak;
    private float rightPeak;

    private bool leftClipping;
    private bool rightClipping;

    // Measure incoming audio without modifying samples

    public void Process(ReadOnlySpan<float> samples, int channels)
    {
        if (samples.IsEmpty || channels is not (1 or 2))
            return;

        float left = 0;
        float right = 0;

        for (int i = 0; i + channels <= samples.Length; i += channels)
        {
            float l = Math.Abs(samples[i]);

            float r = channels == 2 ? Math.Abs(samples[i + 1]) : l;

            if (float.IsFinite(l))
                left = Math.Max(left, l);

            if (float.IsFinite(r))
                right = Math.Max(right, r);
        }

        lock (sync)
        {
            leftPeak = Math.Max(leftPeak, left);
            rightPeak = Math.Max(rightPeak, right);

            leftClipping |= left >= 1.0f;
            rightClipping |= right >= 1.0f;
        }
    }

    // Retrieve accumulated peaks since the previous update

    public (float Left, float Right, bool LeftClip, bool RightClip) Read()
    {
        lock (sync)
        {
            var result = (leftPeak, rightPeak, leftClipping, rightClipping);

            leftPeak = 0;
            rightPeak = 0;

            return result;
        }
    }

    // Reset all meter values

    public void Reset()
    {
        lock (sync)
        {
            leftPeak = 0;
            rightPeak = 0;

            leftClipping = false;
            rightClipping = false;
        }
    }

    // Convert linear amplitude to decibels

    public static double ToDecibels(float amplitude)
    {
        if (amplitude <= 0)
            return -60;

        return Math.Clamp(20.0 * Math.Log10(amplitude), -60, 0);
    }
}