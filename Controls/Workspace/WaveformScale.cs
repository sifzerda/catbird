namespace Catbird.Controls.Workspace;

public static class WaveformScale
{
    public const double Minimum = 0.125;
    public const double Maximum = 256.0;
    public const double Default = 1.0;

    // Leave some space above and below waveform peaks

    private const double FitPadding = 0.90;

    public static double ZoomIn(double current)
    {
        return Clamp(current * 2.0);
    }

    public static double ZoomOut(double current)
    {
        return Clamp(current / 2.0);
    }

    public static double Fit(double peak)
    {
        if (!double.IsFinite(peak) || peak <= 0)
            return Default;

        return Clamp(FitPadding / peak);
    }

    public static double Clamp(double scale)
    {
        if (!double.IsFinite(scale))
            return Default;

        return Math.Clamp(scale, Minimum, Maximum);
    }

    public static float ScaleAmplitude(float amplitude, double scale)
    {
        return (float)Math.Clamp(
            amplitude * Clamp(scale), -1.0, 1.0);
    }

    public static string FormatPercentage(double scale)
    {
        return $"{scale * 100:0.##}%";
    }
}