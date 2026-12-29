using System.IO;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunRecentTests()
    {
        Run("Recent recordings retain five distinct IDs after restart", () =>
        {
            string dir = Path.Combine(TestDirectory, "recent-recordings");
            var recent = new RecentHistory(dir);
            var ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
            foreach (var id in ids) Check(recent.Touch(id), "Save failed");
            recent.Touch(ids[2]);
            Check(new RecentHistory(dir).Recordings.SequenceEqual(new[] { ids[2], ids[5], ids[4], ids[3], ids[1] }), "Ordering");
        });
        Run("Recent project deduplication and removal preserve files", () =>
        {
            string dir = Path.Combine(TestDirectory, "recent-projects");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "A.catbird");
            File.WriteAllText(path, "keep");
            var recent = new RecentHistory(dir);
            recent.Touch(path.ToUpperInvariant());
            recent.Touch(path);
            Check(new RecentHistory(dir).Projects.Single() == path, "Duplicate");
            Check(recent.Forget(path) && new RecentHistory(dir).Projects.Count == 0, "Forget");
            recent.Touch(path);
            recent.Touch(Guid.NewGuid());
            Check(recent.Clear(), "Clear");
            var empty = new RecentHistory(dir);
            Check(empty.Projects.Count + empty.Recordings.Count == 0 && File.ReadAllText(path) == "keep", "Clear changed project");
        });
        Run("Damaged history and unavailable storage", () =>
        {
            string dir = Path.Combine(TestDirectory, "recent-invalid");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "recent.json");
            File.WriteAllText(file, "{");
            Check(new RecentHistory(dir).Projects.Count == 0, "Damaged JSON");
            Check(!new RecentHistory(file).Touch(Guid.NewGuid()), "Invalid directory accepted");
        });
    }
}
