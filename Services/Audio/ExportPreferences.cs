using System.IO;
using System.Text.Json;

namespace Catbird.Services.Audio;

public sealed class ExportPreferences
{
    public int Format { get; set; }
    public int WavBits { get; set; } = 24;
    public int FlacBits { get; set; } = 24;
    public int CompressionIndex { get; set; } = 1;
    public string Folder { get; set; } = "";
    public Dictionary<string, int> Rates { get; set; } = new();

    public int Rate(int format, int channels, IReadOnlyList<int> choices, int fallback) =>
        Rates.TryGetValue($"{format}/{channels}", out int saved) && choices.Contains(saved) ? saved : fallback;

    public static ExportPreferences Load(string path)
    {
        try
        {
            var prefs = JsonSerializer.Deserialize<ExportPreferences>(File.ReadAllText(path)) ?? new();
            if (prefs.Format is < 0 or > 5) prefs.Format = 0;
            if (prefs.WavBits is not (16 or 24 or 32)) prefs.WavBits = 24;
            if (prefs.FlacBits is not (16 or 24)) prefs.FlacBits = 24;
            if (prefs.CompressionIndex is < 0 or > 2) prefs.CompressionIndex = 1;
            prefs.Rates ??= new();
            prefs.Folder ??= "";
            return prefs;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
