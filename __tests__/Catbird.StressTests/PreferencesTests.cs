using System.IO;
using System.Text.Json;
using Catbird.Models;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunPreferencesTests()
    {
        Run("Preferences retain loop mode and load older settings", () =>
        {
            var old = JsonSerializer.Deserialize<ApplicationSettings>("{}")!;
            Check(!old.LoopPlayback, "Legacy loop default");
            old.LoopPlayback = true;
            Check(JsonSerializer.Deserialize<ApplicationSettings>(JsonSerializer.Serialize(old))!.LoopPlayback, "Loop setting lost");
        });
        Run("Preferences restore files after audio save failure", () =>
        {
            string dir = Directory.CreateDirectory(Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"))).FullName;
            string name = Path.Combine(dir, "name.txt"), export = Path.Combine(dir, "export.json");
            File.WriteAllText(name, "before");
            try
            {
                PreferenceCommit.Save(name, () => File.WriteAllText(name, "after"),
                    export, () => File.WriteAllText(export, "{}"), () => throw new IOException("test"));
            }
            catch (IOException)
            {
                Check(File.ReadAllText(name) == "before" && !File.Exists(export), "Incomplete rollback");
                return;
            }
            throw new Exception("Expected save failure");
        });
    }
}
