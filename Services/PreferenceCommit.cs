using System.IO;

namespace Catbird.Services;

public static class PreferenceCommit
{
    // The three existing writers replace their own files atomically.
    public static void Save(string namePath, Action saveName, string exportPath, Action saveExport, Action saveAudio)
    {
        static byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
        static void Restore(string path, byte[]? data)
        {
            if (data == null) File.Delete(path);
            else File.WriteAllBytes(path, data);
        }

        var name = Read(namePath);
        var export = Read(exportPath);
        saveName();
        try
        {
            saveExport();
            try { saveAudio(); }
            catch { Restore(exportPath, export); throw; }
        }
        catch { Restore(namePath, name); throw; }
    }
}
