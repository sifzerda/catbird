using System.IO;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunExportPreferenceTests()
    {
        string path = Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"), "export.json");
        Run("Export defaults and damaged preferences", () =>
        {
            Check(ExportPreferences.Load(path).WavBits == 24, "Missing preferences default.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "invalid");
            Check(ExportPreferences.Load(path).Format == 0, "Invalid JSON default.");
            File.WriteAllText(path, """{"Format":9,"FlacBits":32,"Rates":null,"CompressionIndex":-1}""");
            var p = ExportPreferences.Load(path);
            Check(p.Format == 0 && p.FlacBits == 24 && p.CompressionIndex == 1 && p.Rates.Count == 0,
                "Invalid preferences not repaired.");
        });
        Run("Export format and folder persist independently of bitrate", () =>
        {
            var p = new ExportPreferences { WavBits = 32, FlacBits = 16, Format = 4, Folder = TestDirectory };
            p.Rates["4/2"] = 320;
            p.Rates["4/1"] = 96;
            p.Save(path);
            p.CompressionIndex = 2;
            p.Save(path);
            var saved = ExportPreferences.Load(path);
            Check(saved.WavBits == 32 && saved.FlacBits == 16 && saved.Format == 4 &&
                saved.CompressionIndex == 2 && saved.Folder == TestDirectory, "Settings did not persist.");
            Check(saved.Rate(4, 2, [128, 320], 128) == 320 && saved.Rate(4, 1, [96, 128], 128) == 96,
                "Channel settings mixed.");
            Check(saved.Rate(4, 2, [128, 192], 128) == 128 && saved.Rate(3, 2, [128, 320], 128) == 128,
                "Unsupported bitrate or incorrect format.");
        });
    }
}
