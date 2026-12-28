using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Catbird.Services;

public static class RecordingNames
{
    public const string Default = "Recording {date} {time}";
    private static readonly Regex Reserved = new(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]) *(\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Create(string template, DateTime now, string device, string host, int rate,
        int channels, IEnumerable<string> names)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string pattern = template.Trim();
        if (pattern.Length == 0 || pattern.Length > 120 || pattern.EndsWith('.') || pattern.IndexOfAny(invalid) >= 0)
            throw new FormatException("Use 1–120 valid filename characters and avoid a final full stop.");
        string clean = new string(device.Select(c => invalid.Contains(c) || c is '{' or '}' ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (clean.Length == 0) clean = "Input";
        if (clean.Length > 48) clean = clean[..(char.IsHighSurrogate(clean[47]) ? 47 : 48)];
        var culture = CultureInfo.InvariantCulture;
        string text = pattern.Replace("{date}", now.ToString("yyyy-MM-dd", culture))
            .Replace("{time}", now.ToString("HH-mm-ss", culture))
            .Replace("{device}", clean).Replace("{host}", host)
            .Replace("{rate}", rate.ToString(culture))
            .Replace("{channels}", channels == 1 ? "Mono" : "Stereo");
        bool numbered = text.Contains("{take}");
        string check = text.Replace("{take}", "001");
        if (check.Contains('{') || check.Contains('}')) throw new FormatException("Unknown placeholder. Use the lowercase names shown above.");
        if (Reserved.IsMatch(check)) throw new FormatException("Choose a name that Windows does not reserve.");
        var used = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        for (int n = 1; ; n++)
        {
            string number = n.ToString("D3", culture);
            string suffix = numbered || n == 1 ? "" : $" ({n})";
            string name = text.Replace("{take}", number);
            if (name.Length > 120) throw new FormatException("The resulting name exceeds 120 characters. Shorten the template.");
            int limit = 120 - suffix.Length;
            if (name.Length > limit)
                name = name[..(char.IsHighSurrogate(name[limit - 1]) ? limit - 1 : limit)];
            if (used.Add(name + suffix)) return name + suffix;
        }
    }

    public static string Load(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Default; }
    }

    public static void Save(string file, string template)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, template.Trim());
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
