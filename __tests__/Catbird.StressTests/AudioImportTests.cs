using System.IO;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunAudioImportTests()
    {
        string root = Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"));
        Run("Cancelled import creates no session", () =>
        {
            try { AudioImportService.ImportAsync("unused.wav", root, new CancellationToken(true)).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                Check(!Directory.Exists(root), "Cancelled import left a directory.");
                return;
            }
            throw new Exception("Expected cancellation.");
        });
        string? encoder = Mp3ExportService.FindEncoder();
        if (encoder == null || !File.Exists(Path.Combine(Path.GetDirectoryName(encoder)!, "ffprobe.exe")))
        {
            Console.WriteLine("[SKIP] Audio import needs FFmpeg and FFprobe.");
            return;
        }
        Run("Import preserves WAV and creates independent editable sessions", () =>
        {
            var s = CreatePlaybackTestSession();
            var timeline = AudioTimeline.FromRecording(s.Id, s.FrameCount, s.SampleRate, s.Channels);
            string wav = Path.Combine(TestDirectory, $"Import test {Guid.NewGuid():N}.wav");
            WavExportService.ExportAsync(s, timeline, WavEncoding.Float32, wav).GetAwaiter().GetResult();
            var original = File.ReadAllBytes(wav);
            var first = AudioImportService.ImportAsync(wav, root).GetAwaiter().GetResult();
            var second = AudioImportService.ImportAsync(wav, root).GetAwaiter().GetResult();
            Check(first.Id != second.Id && first.HasUnsavedChanges && first.ProjectPath == null, "Import session identity failed.");
            Check(first.FrameCount == s.FrameCount && first.Channels == s.Channels && first.SampleRate == s.SampleRate,
                "Imported format changed.");
            Check(File.ReadAllBytes(first.AudioPath).SequenceEqual(File.ReadAllBytes(s.AudioPath)), "PCM changed.");
            Check(original.SequenceEqual(File.ReadAllBytes(wav)), "Original WAV changed.");
        });
        Run("Invalid WAV leaves no imported recording", () =>
        {
            string source = Path.Combine(TestDirectory, $"Broken-{Guid.NewGuid():N}.wav");
            File.WriteAllText(source, "invalid");
            string target = Path.Combine(root, "failed");
            try { AudioImportService.ImportAsync(source, target).GetAwaiter().GetResult(); }
            catch (InvalidDataException)
            {
                Check(!Directory.Exists(target) || !Directory.EnumerateFileSystemEntries(target).Any(), "Partial import.");
                return;
            }
            throw new Exception("Invalid WAV accepted.");
        });
    }
}
