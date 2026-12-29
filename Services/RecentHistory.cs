using System.IO;
using System.Text.Json;

namespace Catbird.Services;

public sealed class RecentHistory
{
    private readonly string file;
    private readonly List<Guid> recordings = [];
    private readonly List<string> projects = [];
    public IReadOnlyList<Guid> Recordings => recordings;
    public IReadOnlyList<string> Projects => projects;
    private sealed record Entries(Guid[]? Recordings, string[]? Projects);

    public RecentHistory(string directory)
    {
        file = Path.Combine(directory, "recent.json");
        try
        {
            if (!File.Exists(file)) return;
            var data = JsonSerializer.Deserialize<Entries>(File.ReadAllText(file));
            recordings.AddRange((data?.Recordings ?? []).Where(id => id != Guid.Empty).Distinct().Take(5));
            projects.AddRange((data?.Projects ?? []).Where(p => !string.IsNullOrWhiteSpace(p) &&
                Path.IsPathFullyQualified(p) && p.EndsWith(".catbird", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(5));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public bool Touch(Guid id)
    {
        if (id == Guid.Empty) return false;
        recordings.Remove(id);
        recordings.Insert(0, id);
        if (recordings.Count > 5) recordings.RemoveAt(5);
        return Save();
    }

    public bool Touch(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".catbird", StringComparison.OrdinalIgnoreCase)) return false;
        projects.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        projects.Insert(0, path);
        if (projects.Count > 5) projects.RemoveAt(5);
        return Save();
    }

    public bool Forget(string path)
    {
        projects.Remove(path);
        return Save();
    }

    public bool Clear()
    {
        recordings.Clear();
        projects.Clear();
        return Save();
    }

    private bool Save()
    {
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(new Entries(recordings.ToArray(), projects.ToArray())));
            File.Move(temp, file, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { System.Diagnostics.Debug.WriteLine(ex); }
        }
    }
}
