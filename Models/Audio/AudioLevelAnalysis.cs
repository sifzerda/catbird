namespace Catbird.Models.Audio;

public sealed class AudioLevelAnalysis
{
    public float LeftPeak { get; init; }

    public float RightPeak { get; init; }

    public double LeftRms { get; init; }

    public double RightRms { get; init; }

    public long ClippedSamples { get; init; }

    public long FrameCount { get; init; }

    public float Peak => Math.Max(LeftPeak, RightPeak);

    public double PeakDb => ToDecibels(Peak);

    public double LeftPeakDb => ToDecibels(LeftPeak);

    public double RightPeakDb => ToDecibels(RightPeak);

    public double LeftRmsDb => ToDecibels(LeftRms);

    public double RightRmsDb => ToDecibels(RightRms);

    public bool HasClipping => ClippedSamples > 0;

    public bool IsSilent => Peak == 0;

    public double NormalisationGainDb => IsSilent ? 0 : -1.0 - PeakDb;

    private static double ToDecibels(double amplitude)
    {
        return amplitude > 0
            ? 20.0 * Math.Log10(amplitude)
            : double.NegativeInfinity;
    }
}