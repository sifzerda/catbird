using System.IO;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunProjectBackupTests()
    {
        static string Project() => Path.Combine(TestDirectory, Guid.NewGuid().ToString("N") + ".catbird");
        Run("Project backups retain three previous saves and leave unrelated files alone", () =>
        {
            var service = new ProjectFileService();
            var session = CreatePlaybackTestSession();
            string path = Project();
            string folder = ProjectBackups.Folder(path);
            service.SaveAsync(session, path).GetAwaiter().GetResult();
            Check(!Directory.Exists(folder), "Unexpected backup on first save");
            Directory.CreateDirectory(folder);
            string keep = Path.Combine(folder, "keep.cbbackup");
            File.WriteAllText(keep, "keep");
            var versions = new List<byte[]>();
            for (int i = 1; i <= 5; i++)
            {
                versions.Add(File.ReadAllBytes(path));
                session.Name = $"Take {i}";
                service.SaveAsync(session, path).GetAwaiter().GetResult();
            }
            var files = Directory.GetFiles(folder, "*.cbbackup").Where(p => p != keep)
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            Check(files.Length == 3 && File.ReadAllText(keep) == "keep", "Retention");
            for (int i = 0; i < 3; i++)
                Check(File.ReadAllBytes(files[i]).SequenceEqual(versions[i + 2]), "Wrong version");
        });
        Run("Restore project backup as independent unsaved audio", () =>
        {
            var service = new ProjectFileService();
            var s = CreatePlaybackTestSession();
            string path = Project();
            service.SaveAsync(s, path).GetAwaiter().GetResult();
            s.Name = "Changed";
            service.SaveAsync(s, path).GetAwaiter().GetResult();
            byte[] before = File.ReadAllBytes(path);
            string backup = Directory.GetFiles(ProjectBackups.Folder(path)).Single();
            var copy = ProjectBackups.RestoreAsync(backup, TestDirectory).GetAwaiter().GetResult();
            Check(copy.HasUnsavedChanges && copy.ProjectPath == null && copy.Id != s.Id, "Restore linked to original");
            Check(File.ReadAllBytes(copy.AudioPath).SequenceEqual(File.ReadAllBytes(s.AudioPath)), "Audio changed");
            Check(File.Exists(backup) && before.SequenceEqual(File.ReadAllBytes(path)), "Original changed");
        });
        Run("Blocked backup directory protects existing project", () =>
        {
            var service = new ProjectFileService();
            var s = CreatePlaybackTestSession();
            string path = Project();
            service.SaveAsync(s, path).GetAwaiter().GetResult();
            var original = File.ReadAllBytes(path);
            File.WriteAllText(ProjectBackups.Folder(path), "block");
            s.Name = "Replacement";
            bool failed = false;
            try { service.SaveAsync(s, path).GetAwaiter().GetResult(); }
            catch (IOException) { failed = true; }
            Check(failed && original.SequenceEqual(File.ReadAllBytes(path)), "Overwrite without backup");
        });
    }
}
