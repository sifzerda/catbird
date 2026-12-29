using System.IO;
using System.Text.Json;
using Catbird.Models;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services;

public sealed class SessionSpace
{
    public sealed class Usage(string folder)
    {
        public string Folder { get; } = folder;
        public long Audio, Peaks, Other, Eligible;
        public int Count, Skipped;
        public string Summary => $"{Count} sessions    ·    {Size(Audio + Peaks + Other)} total    ·    {Size(Eligible)} removable";
        public string Details => $"Audio and clips  {Size(Audio)}     Waveforms  {Size(Peaks)}     Other  {Size(Other)}" +
            (Skipped > 0 ? $"     Skipped  {Skipped}" : "");
    }

    private sealed record Candidate(RecordingSession Session, string Folder, string Path, long Bytes, DateTime Modified);
    private readonly List<Candidate> candidates = [];
    public List<Usage> Locations { get; } = [];
    public long Removable => Locations.Sum(x => x.Eligible);
    public int FileCount => candidates.Count;

    public static string Size(long bytes) => bytes switch
    {
        >= 1073741824 => $"{bytes / 1073741824d:N2} GiB",
        >= 1048576 => $"{bytes / 1048576d:N2} MiB",
        >= 1024 => $"{bytes / 1024d:N1} KiB",
        _ => $"{bytes:N0} B"
    };

    private static bool Regular(string path) =>
        (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0;

    private static bool ValidLocation(RecordingSession s, string folder)
    {
        if (s.IsDemo || !string.Equals(Path.GetFullPath(s.SessionDirectory),
            Path.Combine(folder, s.Id.ToString("N")), StringComparison.OrdinalIgnoreCase)) return false;
        for (var dir = new DirectoryInfo(s.SessionDirectory); dir != null; dir = dir.Parent)
            if ((File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    private static bool Closed(RecordingSession s)
    {
        if (s.IsOpen || s.IsRecording || s.RequiresRecovery || !Regular(s.MetadataPath) ||
            !Regular(s.AudioPath) || new FileInfo(s.AudioPath).Length == 0) return false;
        var meta = JsonSerializer.Deserialize<RecordingSessionMetadata>(File.ReadAllText(s.MetadataPath));
        return meta != null && meta.Id == s.Id && !meta.IsOpen && !meta.WasRecording;
    }

    private static bool Temporary(string name) =>
        name.Length == 51 && name.StartsWith("waveform.peaks.", StringComparison.Ordinal) &&
        name.EndsWith(".tmp", StringComparison.Ordinal) && Guid.TryParseExact(name.AsSpan(15, 32), "N", out _);

    private static bool Verified(FileInfo file)
    {
        file.Refresh();
        if (!Regular(file.FullName) || file.Length < 44) return false;
        if (file.Name != "waveform.peaks" &&
            (!Temporary(file.Name) || file.LastWriteTimeUtc > DateTime.UtcNow.AddHours(-24))) return false;
        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
        using var reader = new BinaryReader(stream);
        return reader.ReadBytes(8).AsSpan().SequenceEqual("CATPEAKS"u8) && reader.ReadInt32() == 2;
    }

    private static bool Unavailable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException;

    public static SessionSpace Scan(IEnumerable<string> folders, IEnumerable<RecordingSession> sessions)
    {
        var result = new SessionSpace();
        var byRoot = sessions.Where(s => !s.IsDemo).ToLookup(s => Path.GetDirectoryName(s.SessionDirectory),
            StringComparer.OrdinalIgnoreCase);
        foreach (string folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var usage = new Usage(folder);
            result.Locations.Add(usage);
            if (!Directory.Exists(folder)) { usage.Skipped++; continue; }
            foreach (var s in byRoot[folder])
            {
                try
                {
                    if (!ValidLocation(s, folder)) { usage.Skipped++; continue; }
                    usage.Count++;
                    foreach (var file in new DirectoryInfo(s.SessionDirectory).EnumerateFiles())
                    {
                        try
                        {
                            if (!Regular(file.FullName)) { usage.Skipped++; continue; }
                            if (file.Name == "audio.pcm" || ClipFiles.IsClip(file.Name)) usage.Audio += file.Length;
                            else if (file.Name == "waveform.peaks" || Temporary(file.Name))
                            {
                                usage.Peaks += file.Length;
                                if (!Closed(s) || !Verified(file)) continue;
                                result.candidates.Add(new Candidate(s, folder, file.FullName, file.Length, file.LastWriteTimeUtc));
                                usage.Eligible += file.Length;
                            }
                            else usage.Other += file.Length;
                        }
                        catch (Exception ex) when (Unavailable(ex)) { usage.Skipped++; }
                    }
                }
                catch (Exception ex) when (Unavailable(ex)) { usage.Skipped++; }
            }
        }
        return result;
    }

    public (long Bytes, int Removed, int Skipped) Clean()
    {
        long bytes = 0;
        int removed = 0;
        foreach (var item in candidates)
        {
            try
            {
                var file = new FileInfo(item.Path);
                if (!ValidLocation(item.Session, item.Folder) || !Closed(item.Session) || !Verified(file) ||
                    file.Length != item.Bytes || file.LastWriteTimeUtc != item.Modified) continue;
                File.Delete(item.Path);
                bytes += item.Bytes;
                removed++;
            }
            catch (Exception ex) when (Unavailable(ex)) { }
        }
        return (bytes, removed, candidates.Count - removed);
    }
}
