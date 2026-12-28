using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

public static class GainEdit
{
    public const double CeilingDb = -0.1;

    public static double CheckGain(double peak, double db, bool allowClipping)
    {
        if (!double.IsFinite(db) || db < -60 || db > 60)
            throw new ArgumentOutOfRangeException(nameof(db), "Enter a gain between -60 and +60 dB.");
        if (!double.IsFinite(peak) || peak <= 0)
            throw new InvalidOperationException("This region contains no measurable audio.");
        double multiplier = Math.Pow(10, db / 20);
        if (peak * multiplier > float.MaxValue)
            throw new InvalidOperationException("Gain exceeds the audio format limit.");
        if (!allowClipping && 20 * Math.Log10(peak) + db > CeilingDb + 1e-10)
            throw new InvalidOperationException("Reduce gain to keep the peak at or below -0.1 dBFS.");
        return multiplier;
    }

    public static void Apply(SessionEditState state, AudioEditRange selection, long cursor,
        double peak, double db, bool allowClipping = false)
    {
        if (db == 0) return;
        ApplyFactor(state, selection, cursor, CheckGain(peak, db, allowClipping),
            $"Gain {db:+0.##;-0.##;0} dB");
    }

    public static double NormalisationDb(double peak, double target)
    {
        if (!double.IsFinite(target) || target < -60 || target > CeilingDb)
            throw new ArgumentOutOfRangeException(nameof(target));
        if (!double.IsFinite(peak) || peak <= 0 || peak > float.MaxValue)
            throw new InvalidOperationException("Cannot normalise silence or an invalid peak.");
        double db = target - 20 * Math.Log10(peak);
        return Math.Abs(db) < 0.00001 ? 0 : db;
    }

    public static void Normalise(SessionEditState state, AudioEditRange selection, long cursor,
        double peak, double target)
    {
        if (NormalisationDb(peak, target) == 0) return;
        double factor = Math.Pow(10, target / 20) / peak;
        ApplyFactor(state, selection, cursor, factor, $"Normalise to {target:0.##} dBFS");
    }

    private static void ApplyFactor(SessionEditState state, AudioEditRange selection, long cursor,
        double factor, string description)
    {
        var source = state.Timeline;
        source.ValidateRange(selection);
        var range = selection.IsEmpty ? AudioEditRange.Full(source.TotalFrames) : selection;
        if (range.IsEmpty) throw new InvalidOperationException("Empty recording.");
        var replacement = new AudioTimeline(source.SampleRate, source.Channels,
            source.Slice(range).Segments.Select(s => s.ApplyGain(factor)));
        var result = source.Replace(range, replacement);
        state.History.CaptureView(selection, cursor);
        state.ApplyEdit(description, result, selection, cursor);
    }
}
