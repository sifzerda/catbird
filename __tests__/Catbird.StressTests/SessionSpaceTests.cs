using System.IO;
using Catbird.Models;
using Catbird.Services;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunSessionSpaceTests()
    {
        static RecordingSession Fixture()
        {
            var storage = new SessionStorageService(Path.Combine(TestDirectory, Guid.NewGuid().ToString("N")));
            var s = storage.CreateSession("Storage test");
            s.IsOpen = false;
            s.FrameCount = 1024;
            File.WriteAllBytes(s.AudioPath, new byte[8192]);
            storage.SaveMetadata(s);
            new WaveformPyramidService().Generate(s.AudioPath, s.PeaksPath, new AudioFormat(48000, 2));
            return s;
        }

        static SessionSpace Scan(RecordingSession s) =>
            SessionSpace.Scan(new[] { Path.GetDirectoryName(s.SessionDirectory)! }, new[] { s });

        Run("Storage cleanup preserves PCM, clips, edits and recovery files", () =>
        {
            var s = Fixture();
            string[] names = [$"clip-{Guid.NewGuid():N}.pcm", "edits.json", "session.json.tmp", "edits.json.bak", "unknown.tmp"];
            foreach (string name in names) File.WriteAllBytes(Path.Combine(s.SessionDirectory, name), new byte[10]);
            var report = Scan(s);
            Check(report.Locations.Single().Audio == 8202 && report.FileCount == 1, "Accounting");
            var result = report.Clean();
            Check(result.Removed == 1 && result.Bytes == report.Removable && !File.Exists(s.PeaksPath), "Cleanup");
            Check(File.Exists(s.MetadataPath) && new FileInfo(s.AudioPath).Length == 8192 &&
                names.All(n => File.Exists(Path.Combine(s.SessionDirectory, n))), "Protected file lost");
        });

        Run("Storage cleanup skips reopened and recovery sessions", () =>
        {
            var s = Fixture();
            var report = Scan(s);
            s.IsOpen = true;
            Check(report.Clean().Skipped == 1 && Scan(s).FileCount == 0, "Open session");
            s.IsOpen = false;
            s.RequiresRecovery = true;
            Check(Scan(s).FileCount == 0 && File.Exists(s.PeaksPath), "Recovery session");
        });

        Run("Storage cleanup rechecks file changes and cache signature", () =>
        {
            var s = Fixture();
            var report = Scan(s);
            File.AppendAllText(s.PeaksPath, "changed");
            Check(report.Clean().Skipped == 1, "Changed cache");
            File.WriteAllBytes(s.PeaksPath, new byte[64]);
            Check(Scan(s).FileCount == 0 && File.Exists(s.PeaksPath), "Unrecognised file");
        });

        Run("Storage cleanup respects waveform temporary file age", () =>
        {
            var s = Fixture();
            string old = s.PeaksPath + $".{Guid.NewGuid():N}.tmp";
            string fresh = s.PeaksPath + $".{Guid.NewGuid():N}.tmp";
            File.Copy(s.PeaksPath, old);
            File.Move(s.PeaksPath, fresh);
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
            Check(Scan(s).Clean().Removed == 1 && File.Exists(fresh) && !File.Exists(old), "Age limit");
        });
    }
}
