using System.Globalization;
using System.IO;
using Catbird.Models;

namespace Catbird.Services;

public static class ProjectBackups
{
    public const int Limit = 3;
    private const string Stamp = "yyyy-MM-dd_HH-mm-ss-fffffff";
    private const string Extension = ".cbbackup";

    public static string Folder(string project) => Path.GetFullPath(project) + ".backups";

    private static bool Managed(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        return name.Length == Stamp.Length + 33 && name[Stamp.Length] == '_' &&
            DateTime.TryParseExact(name[..Stamp.Length], Stamp, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _) && Guid.TryParseExact(name[(Stamp.Length + 1)..], "N", out _) &&
            string.Equals(Path.GetExtension(file), Extension, StringComparison.OrdinalIgnoreCase);
    }

    private static void CheckFolder(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The project backup directory cannot be a link or junction.");
    }

    internal static void Publish(string temporary, string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(target))
        {
            File.Move(temporary, target, false);
            return;
        }

        if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Save the project to a regular file.");
        string folder = Folder(target);
        Directory.CreateDirectory(folder);
        CheckFolder(folder);
        string[] previous = Directory.EnumerateFiles(folder, "*" + Extension)
            .Where(Managed).OrderByDescending(p => p, StringComparer.Ordinal).ToArray();
        var now = DateTime.UtcNow;
        if (previous.Length > 0)
        {
            var latest = DateTime.ParseExact(Path.GetFileName(previous[0])[..Stamp.Length], Stamp,
                CultureInfo.InvariantCulture);
            if (latest >= now) now = latest.AddTicks(1);
        }
        string backup = Path.Combine(folder, now.ToString(Stamp, CultureInfo.InvariantCulture) +
            "_" + Guid.NewGuid().ToString("N") + Extension);
        token.ThrowIfCancellationRequested();
        // The old file becomes the backup during replacement. Never retry without backup.
        File.Replace(temporary, target, backup);

        // A locked old backup must not turn an already completed save into a failure.
        foreach (string expired in previous.Skip(Limit - 1))
        {
            try
            {
                CheckFolder(folder);
                if ((File.GetAttributes(expired) & FileAttributes.ReparsePoint) == 0)
                    File.Delete(expired);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }

    public static async Task<RecordingSession> RestoreAsync(string backup, string sessionsDirectory,
        CancellationToken token = default)
    {
        if (!string.Equals(Path.GetExtension(backup), Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a Catbird backup file.");
        var session = await new ProjectFileService().OpenAsync(backup, sessionsDirectory, token);
        session.ProjectPath = null;
        session.HasUnsavedChanges = true;
        session.Name += " (restored)";
        return session;
    }
}
