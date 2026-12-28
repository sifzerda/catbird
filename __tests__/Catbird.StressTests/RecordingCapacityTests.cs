using Catbird.Models;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunRecordingCapacityTests()
    {
        var stereo = new AudioFormat(48000, 2);
        long reserve = RecordingCapacity.Reserve;
        Run("Capacity accounts for 32-bit PCM and reserve", () =>
        {
            long free = reserve + 2764800000L;
            Check(RecordingCapacity.Remaining(free, stereo) == TimeSpan.FromHours(2), "Stereo time");
            Check(RecordingCapacity.Remaining(free, new AudioFormat(48000, 1)) == TimeSpan.FromHours(4), "Mono time");
            Check(RecordingCapacity.Remaining(free, new AudioFormat(96000, 2)) == TimeSpan.FromHours(1), "96 kHz time");
        });
        Run("Capacity reserve and clock boundaries", () =>
        {
            Check(RecordingCapacity.Remaining(reserve - 1, stereo) == TimeSpan.Zero, "Negative remaining time");
            Check(RecordingCapacity.Remaining(reserve, stereo) == TimeSpan.Zero, "Reserve was counted");
            Check(RecordingCapacity.Clock(TimeSpan.FromHours(49)) == "49:00:00", "Hours wrapped");
        });
        Run("Recording capacity warning thresholds", () =>
        {
            foreach (var (seconds, expected) in new[] { (901, 0), (900, 15), (301, 15), (300, 5), (0, 5) })
                Check(RecordingCapacity.WarningMinutes(TimeSpan.FromSeconds(seconds)) == expected, "Warning boundary");
        });
    }
}
