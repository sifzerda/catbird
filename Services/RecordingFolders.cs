using System.IO;
using System.Text.Json;

namespace Catbird.Services;

public sealed class RecordingFolders
{
    private static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
    private readonly string config;
    private string[] roots;
    public string Default { get; }
    public string Active { get; private set; }
    public string? Warning { get; }
    public IReadOnlyList<string> Roots => roots;

    public RecordingFolders(string settingsDirectory)
    {
        Default = Path.GetFullPath(Path.Combine(settingsDirectory, "Sessions"));
        Directory.CreateDirectory(Default);
        config = Path.Combine(settingsDirectory, "recording-folders.json");
        Active = Default;
        roots = [Default];
        try
        {
            if (!File.Exists(config)) return;
            var saved = JsonSerializer.Deserialize<string[]>(File.ReadAllText(config));
            if (saved == null || saved.Length == 0) throw new InvalidDataException("Empty storage settings.");
            foreach (string item in saved) ValidateName(item);
            roots = saved.Append(Default).Distinct(Same).ToArray();
            if (!Same.Equals(roots[0], Default)) CheckWritable(roots[0]);
            Active = roots[0];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            Warning = $"Using default recording storage for this run. {ex.Message}";
        }
    }

    private void ValidateName(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !Same.Equals(Path.GetFullPath(path), path) || path.StartsWith(@"\\") ||
            (!Same.Equals(path, Default) && !Same.Equals(Path.GetFileName(path), "Catbird Sessions")))
            throw new InvalidDataException("Choose a local folder for Catbird Sessions.");
    }

    private static bool Under(string path, string root) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    public bool Contains(string path) => roots.Any(root => Same.Equals(path, root) || Under(path, root));

    private static void CheckLocal(string path)
    {
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new IOException("Choose an available local or removable drive.");
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if ((File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Choose a folder without links or junctions.");
    }

    private static void CheckWritable(string path)
    {
        CheckLocal(path);
        using var probe = new FileStream(Path.Combine(path, $".check-{Guid.NewGuid():N}"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
        probe.Flush(true);
    }

    public static string FromParent(string parent) =>
        Path.Combine(Path.GetFullPath(parent), "Catbird Sessions");

    public void Apply(string target, Action saveOtherPreferences)
    {
        ValidateName(target);
        if (Same.Equals(target, Active) && Same.Equals(roots[0], Active))
        {
            saveOtherPreferences();
            return;
        }
        if (!roots.Contains(target, Same))
        {
            if (Contains(target) || roots.Any(r => Under(r, target)))
                throw new IOException("Recording folders cannot be nested.");
            CheckLocal(Path.GetDirectoryName(target)!);
            Directory.CreateDirectory(target);
            CheckLocal(target);
            if (Directory.EnumerateFileSystemEntries(target).Any())
                throw new IOException("Choose a parent with an empty or new Catbird Sessions folder.");
        }
        CheckWritable(target);
        var next = roots.Prepend(target).Distinct(Same).ToArray();
        PreferenceFile.Save(config, JsonSerializer.Serialize(next));
        try { saveOtherPreferences(); }
        catch
        {
            PreferenceFile.Save(config, JsonSerializer.Serialize(roots));
            throw;
        }
        roots = next;
        Active = target;
    }

    public IEnumerable<string> Discover(List<string> warnings)
    {
        foreach (string root in roots)
        {
            string[] directories;
            try
            {
                if (!Same.Equals(root, Default)) CheckLocal(root);
                directories = Directory.GetDirectories(root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add($"Recording folder unavailable: {root}. {ex.Message}");
                continue;
            }
            foreach (string directory in directories) yield return directory;
        }
    }
}
