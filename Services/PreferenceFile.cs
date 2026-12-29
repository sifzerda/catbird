using System.IO;

namespace Catbird.Services;

internal static class PreferenceFile
{
    internal static void Save(string path, string content)
    {
        string target = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, $".catbird-{Guid.NewGuid():N}.tmp");
        bool owned = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                using var writer = new StreamWriter(stream);
                writer.Write(content);
            }
            File.Move(temp, target, true);
            owned = false;
        }
        finally
        {
            if (owned)
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { System.Diagnostics.Debug.WriteLine(ex); }
            }
        }
    }
}
