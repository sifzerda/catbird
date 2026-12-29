using System.IO;
using Catbird.Models;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Recording;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunAudioExtentTests()
    {
        var storage = new AudioStorageService();
        static RecordingSession Fixture(int channels, long frames)
        {
            var metadata = new RecordingSessionMetadata
            {
                Name = "File inspection", Channels = channels, FrameCount = frames, SampleRate = 48000
            };
            string directory = Directory.CreateDirectory(Path.Combine(TestDirectory, metadata.Id.ToString("N"))).FullName;
            return new RecordingSession(metadata, directory);
        }

        foreach (int channels in new[] { 1, 2 })
        {
            Run($"Audio length snapshot and growth ({channels} ch)", () =>
            {
                var s = Fixture(channels, 0);
                int stride = channels * sizeof(float);
                File.WriteAllBytes(s.AudioPath, new byte[4 * stride - 1]);
                var before = storage.InspectAudio(s);
                using (var stream = File.Open(s.AudioPath, FileMode.Append)) stream.WriteByte(0);
                Check(before.Frames == 3 && before.TrailingBytes == stride - 1, "Partial frame");
                Check(storage.ValidateRecording(s) == 4, "Stale file size");
            });
        }

        Run("Missing PCM is distinct from an empty recording", () =>
        {
            var s = Fixture(2, 0);
            Check(storage.InspectWorkspace(s, false) == null, "Expected missing file");
            bool missing = false;
            try { storage.ValidateRecording(s); }
            catch (FileNotFoundException) { missing = true; }
            Check(missing, "Missing recording accepted");
            File.WriteAllBytes(s.AudioPath, Array.Empty<byte>());
            Check(storage.ValidateRecording(s) == 0, "Empty file rejected");
        });

        Run("Partial and shortened recordings retain the last checkpoint", () =>
        {
            var s = Fixture(2, 10);
            var interruption = new RecordingInterruptionService(storage);
            foreach (int bytes in new[] { 72, 81 })
            {
                File.WriteAllBytes(s.AudioPath, new byte[bytes]);
                bool rejected = false;
                try { interruption.InspectRecording(s); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected && s.FrameCount == 10 && new FileInfo(s.AudioPath).Length == bytes, "Changed checkpoint or PCM");
            }
        });

        Run("Waveform refresh respects edits and recovery flags", () =>
        {
            var s = Fixture(2, 2);
            File.WriteAllBytes(s.AudioPath, new byte[32]);
            Check(storage.InspectWorkspace(s, true)?.Frames == 4 && s.FrameCount == 2, "Edit view changed");
            s.RequiresRecovery = true;
            storage.InspectWorkspace(s, false);
            Check(s.FrameCount == 2, "Recovery metadata changed");
            s.RequiresRecovery = false;
            storage.InspectWorkspace(s, false);
            Check(s.FrameCount == 4 && s.HasUnsavedChanges, "Metadata not refreshed");
        });
    }
}
