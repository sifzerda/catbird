using System.IO;
using System.Text.Json.Nodes;
using Catbird.Services;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunStartupRecoveryTests()
    {
        static SessionStorageService Sandbox() =>
            new(Path.Combine(TestDirectory, Guid.NewGuid().ToString("N")));

        foreach (string field in new[] { "Id", "SampleRate", "Channels", "BitsPerSample", "FrameCount" })
        {
            Run($"Recovery rejects missing {field} and uses backup", () =>
            {
                var s = Sandbox().CreateSession("Backup");
                var json = JsonNode.Parse(File.ReadAllText(s.MetadataPath))!.AsObject();
                Check(json.Remove(field), "Missing fixture field");
                json["Name"] = "Incomplete";
                File.WriteAllText(s.MetadataPath, json.ToJsonString());
                var result = new SessionMetadataService().Load(s.SessionDirectory, out string? warning);
                Check(result.Id == s.Id && result.Name == "Backup" && warning != null, "Incomplete primary accepted");
            });
        }

        Run("Startup prefers a valid temporary save over the backup", () =>
        {
            var s = Sandbox().CreateSession("Older");
            var json = JsonNode.Parse(File.ReadAllText(s.MetadataPath))!.AsObject();
            json["Name"] = "Newer";
            File.WriteAllText(s.MetadataPath + ".tmp", json.ToJsonString());
            File.WriteAllText(s.MetadataPath, "{");
            var result = new SessionMetadataService().Load(s.SessionDirectory, out string? warning);
            Check(result.Name == "Newer" && warning != null, "Wrong recovery order");
        });

        Run("Locked primary metadata is never replaced from backup", () =>
        {
            var s = Sandbox().CreateSession("Locked");
            bool refused = false;
            using (var locked = File.Open(s.MetadataPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                try { new SessionMetadataService().Load(s.SessionDirectory, out _); }
                catch (IOException) { refused = true; }
            }
            Check(refused, "Locked metadata bypassed");
        });

        Run("Recovery rejects a concurrent PCM writer and releases the read handle", () =>
        {
            var s = Sandbox().CreateSession("Writer");
            s.FrameCount = 1;
            s.Channels = 2;
            var recovery = new RecordingRecoveryService();
            using (var writer = File.Open(s.AudioPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            {
                writer.SetLength(8);
                Check(recovery.Inspect(s) is { RequiresAttention: true, Recovered: false }, "Writer accepted");
            }
            Check(recovery.Inspect(s) is { Recovered: true, RequiresAttention: false }, "Retry failed");
            using var exclusive = File.Open(s.AudioPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Check(exclusive.Length == 8, "Unexpected PCM length");
        });

        Run("Startup restores blank, closed and interrupted sessions together", () =>
        {
            var storage = Sandbox();
            var blank = storage.CreateSession("Empty");
            var closed = storage.CreateSession("Closed");
            closed.IsOpen = false;
            storage.SaveMetadata(closed);
            var live = storage.CreateSession("Interrupted");
            live.Channels = 2;
            live.IsRecording = true;
            storage.SaveMetadata(live);
            File.WriteAllBytes(live.AudioPath, new byte[80]);
            var manager = new SessionManager(storage);
            manager.Initialise();
            Check(manager.Sessions.Single(s => s.Id == blank.Id).FrameCount == 0, "Missing empty tab");
            Check(manager.ClosedSessions.Single().Id == closed.Id, "Closed session lost");
            Check(manager.Sessions.Single(s => s.Id == live.Id).FrameCount == 10, "Wrong recovered length");
            Check(manager.RecoveryResults.Single().Recovered, "Unexpected recovery results");
            var reopened = new SessionManager(storage);
            reopened.Initialise();
            Check(reopened.RecoveryResults.Count == 0, "Recovery repeated");
        });
    }
}
