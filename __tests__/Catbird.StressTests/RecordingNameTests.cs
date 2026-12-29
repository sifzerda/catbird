using System.IO;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunRecordingNameTests()
    {
        static string Make(string pattern, params string[] names) =>
            RecordingNames.Create(pattern, new DateTime(2026, 12, 29, 9, 2, 3), "Kit/USB", "Wasapi", 48000, 2, names);
        Run("Recording name default and format tokens", () =>
        {
            Check(Make(RecordingNames.Default) == "Recording 2026-12-29 09-02-03", "Default name changed");
            Check(Make("{host} {device} {rate} {channels}") == "Wasapi Kit_USB 48000 Stereo", "Format tokens");
        });
        Run("Recording name numbering and duplicate avoidance", () =>
        {
            Check(Make("Kit {take}", "KIT 001", "Kit 003") == "Kit 002", "Take collision");
            Check(Make("Kit", "kit", "Kit (2)") == "Kit (3)", "Suffix collision");
            string full = new string('x', 120);
            Check(Make(full, full).Length == 120, "Name too long");
        });
        Run("Recording name rejects invalid templates", () =>
        {
            foreach (var pattern in new[] { " ", "CON", "NUL.txt", "Kit.", "{unknown}", "wrong/", "bad{" })
            {
                try { Make(pattern); }
                catch (FormatException) { continue; }
                throw new Exception("Invalid template accepted");
            }
        });
        Run("Recording template persistence", () =>
        {
            string file = Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"), "name.txt");
            Check(RecordingNames.Load(file) == RecordingNames.Default, "Missing settings");
            RecordingNames.Save(file, "Kit");
            RecordingNames.Save(file, "Drums {take}");
            Check(Make(RecordingNames.Load(file)) == "Drums 001", "Saved template lost");
        });
    }
}
