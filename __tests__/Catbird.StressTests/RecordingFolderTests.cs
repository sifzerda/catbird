using System.IO;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunRecordingFolderTests()
    {
        static string Sandbox() => Directory.CreateDirectory(
            Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"))).FullName;

        Run("Switch recording folders and restore sessions from both after restart", () =>
        {
            string root = Sandbox();
            var storage = new SessionStorageService(root);
            var original = storage.CreateSession("Original");
            string other = RecordingFolders.FromParent(root);
            storage.Folders.Apply(other, () => { });
            var second = storage.CreateSession("Second");
            Check(Path.GetDirectoryName(second.SessionDirectory) == other, "New session location");
            var again = new SessionStorageService(root);
            var restored = again.LoadSessions();
            Check(again.SessionsDirectory == other && restored.Count == 2 &&
                restored.Any(s => s.Id == original.Id) && restored.Any(s => s.Id == second.Id), "Restart");
            again.Folders.Apply(again.Folders.Default, () => { });
            Check(new SessionStorageService(root).LoadSessions().Count == 2, "Return to default");
        });

        Run("Unavailable recording folder falls back without losing preference", () =>
        {
            string root = Sandbox();
            var folders = new RecordingFolders(root);
            string target = RecordingFolders.FromParent(root);
            folders.Apply(target, () => { });
            Directory.Move(target, target + "-offline");
            var offline = new RecordingFolders(root);
            Check(offline.Active == offline.Default && offline.Warning != null && !Directory.Exists(target), "Fallback");
            Directory.Move(target + "-offline", target);
            Check(new RecordingFolders(root).Active == target, "Reconnected");
        });

        Run("Reject nested and occupied recording folders", () =>
        {
            string root = Sandbox();
            var folders = new RecordingFolders(root);
            string other = Directory.CreateDirectory(RecordingFolders.FromParent(root)).FullName;
            string marker = Path.Combine(other, "keep.txt");
            File.WriteAllText(marker, "keep");
            foreach (string target in new[] { other, RecordingFolders.FromParent(folders.Default) })
            {
                bool rejected = false;
                try { folders.Apply(target, () => { }); }
                catch (IOException) { rejected = true; }
                Check(rejected && folders.Active == folders.Default, "Unexpected switch");
            }
            Check(File.ReadAllText(marker) == "keep", "Existing file changed");
        });

        Run("Failed preference commit preserves recording location", () =>
        {
            string root = Sandbox();
            var folders = new RecordingFolders(root);
            bool attempted = false;
            try
            {
                folders.Apply(RecordingFolders.FromParent(root), () =>
                {
                    attempted = true;
                    throw new InvalidOperationException("Simulated failure");
                });
            }
            catch (InvalidOperationException) { }
            Check(attempted && folders.Active == folders.Default &&
                new RecordingFolders(root).Active == folders.Default, "Storage rollback");
        });
    }
}
