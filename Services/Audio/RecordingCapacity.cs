using Catbird.Models;

namespace Catbird.Services.Audio;

public static class RecordingCapacity
{
    public const long Reserve = 1L << 30;

    public static TimeSpan Remaining(long free, AudioFormat format)
    {
        long usable = free <= Reserve ? 0 : free - Reserve;
        double seconds = (double)usable / format.BytesPerSecond;
        return seconds >= TimeSpan.MaxValue.TotalSeconds ? TimeSpan.MaxValue : TimeSpan.FromSeconds(seconds);
    }

    public static int WarningMinutes(TimeSpan remaining) =>
        remaining <= TimeSpan.FromMinutes(5) ? 5 : remaining <= TimeSpan.FromMinutes(15) ? 15 : 0;

    public static string Clock(TimeSpan time) =>
        $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
}
