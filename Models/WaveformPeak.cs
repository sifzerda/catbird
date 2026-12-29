namespace Catbird.Models;

public readonly record struct WaveformPeak(
    float LeftMin,
    float LeftMax,
    float RightMin,
    float RightMax)
{
    public const int ByteSize = sizeof(float) * 4;

    public static WaveformPeak Combine(
        WaveformPeak first,
        WaveformPeak second)
    {
        return new WaveformPeak(
            Math.Min(first.LeftMin, second.LeftMin),
            Math.Max(first.LeftMax, second.LeftMax),
            Math.Min(first.RightMin, second.RightMin),
            Math.Max(first.RightMax, second.RightMax));
    }
}