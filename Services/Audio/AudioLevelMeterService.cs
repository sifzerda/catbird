namespace Catbird.Services.Audio;

public sealed class AudioLevelMeterService
{
    private readonly object sync = new();

    private float leftPeak;
    private float rightPeak;

    private bool leftClipping;
    private bool rightClipping;

    // Receive pre-calculated peak measurements

    public void Update(float left, float right)
    {
        lock (sync)
        {
            leftPeak = Math.Max(leftPeak, left);
            rightPeak = Math.Max(rightPeak, right);

            leftClipping |= left >= 1.0f;
            rightClipping |= right >= 1.0f;
        }
    }

    // Retrieve accumulated peaks

    public (float Left, float Right, bool LeftClip, bool RightClip) Read()
    {
        lock (sync)
        {
            var result = (
                leftPeak,
                rightPeak,
                leftClipping,
                rightClipping
            );

            leftPeak = 0;
            rightPeak = 0;

            return result;
        }
    }

    // Reset all measurements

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

        return Math.Clamp(
            20.0 * Math.Log10(amplitude), -60, 0);
    }
}