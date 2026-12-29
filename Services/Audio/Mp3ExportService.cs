using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio;

public static class Mp3ExportService
{
    public static IReadOnlyList<int> Bitrates { get; } =
        Array.AsReadOnly(new[] { 64, 96, 128, 160, 192, 224, 256, 320 });

    public static int OutputRate(int rate) => rate switch
    {
        32000 => 32000,
        44100 or 88200 or 176400 => 44100,
        _ => 48000
    };

    public static long EstimateBytes(TimeSpan duration, int kbps)
    {
        if (!Bitrates.Contains(kbps)) throw new ArgumentOutOfRangeException(nameof(kbps));
        return checked((long)Math.Ceiling(duration.TotalSeconds * kbps * 125.0));
    }

    public static string? FindEncoder()
    {
        var links = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Links");
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var dir in new[] { AppContext.BaseDirectory, links }.Concat(paths))
        {
            var full = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(full)) continue;
            var file = Path.Combine(full, "ffmpeg.exe");
            if (File.Exists(file)) return file;
        }
        return null;
    }

    public static Task<long> ExportAsync(RecordingSession session, AudioTimeline timeline,
        int kbps, string destination, bool overwrite = false, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Bitrates.Contains(kbps)) throw new ArgumentOutOfRangeException(nameof(kbps));
        return FfmpegExport.RunAsync(session, timeline, destination, overwrite, progress,
            cancellationToken, kbps, null, 0);
    }
}
