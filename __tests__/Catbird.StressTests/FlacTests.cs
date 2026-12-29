using System.Diagnostics;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunFlacTests()
    {
        static string NewFile(string ext) => Path.Combine(TestDirectory, $"FLAC test {Guid.NewGuid():N}.{ext}");
        static AudioTimeline Original(RecordingSession s) =>
            AudioTimeline.FromRecording(s.Id, s.FrameCount, s.SampleRate, s.Channels);

        Run("FLAC rejects float and invalid compression", () =>
        {
            var s = CreatePlaybackTestSession();
            int errors = 0;
            foreach (var (format, level) in new[] { (WavEncoding.Float32, 5), (WavEncoding.Pcm16, -1), (WavEncoding.Pcm24, 9) })
            {
                try { FlacExportService.ExportAsync(s, Original(s), format, level, NewFile("flac")).GetAwaiter().GetResult(); }
                catch (ArgumentException) { errors++; }
            }
            Check(errors == 3, "Invalid FLAC parameters accepted.");
        });

        Run("FLAC cancellation preserves existing destination", () =>
        {
            var s = CreatePlaybackTestSession();
            string path = NewFile("flac");
            File.WriteAllText(path, "original");
            try
            {
                FlacExportService.ExportAsync(s, Original(s), WavEncoding.Pcm24, 5, path, true,
                    cancellationToken: new CancellationToken(true)).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Check(File.ReadAllText(path) == "original", "Cancelled export changed destination.");
                return;
            }
            throw new Exception("Expected cancellation.");
        });

        string? ffmpeg = Mp3ExportService.FindEncoder();
        if (ffmpeg == null)
        {
            Console.WriteLine("[SKIP] FLAC round trips require ffmpeg.exe.");
            return;
        }

        foreach (var format in new[] { WavEncoding.Pcm16, WavEncoding.Pcm24 })
        {
            Run($"FLAC {(int)format}-bit edited selection matches WAV", () =>
            {
                var meta = new RecordingSessionMetadata { FrameCount = 20003, SampleRate = 96000, Channels = 2 };
                string folder = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N"))).FullName;
                var s = new RecordingSession(meta, folder);
                var audio = new float[40006];
                for (int i = 0; i < audio.Length; i++)
                    audio[i] = ((i * 31) % 233 - 116) / 128f;
                using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(96000, 2))) writer.Write(audio);
                var edited = new AudioTimeline(96000, 2,
                    [new AudioSegment(s.Id, 12000, 8000, 0.5), new AudioSegment(s.Id, 0, 12000)]);
                var selected = edited.Slice(new AudioEditRange(23, 19997));
                string wav = NewFile("wav");
                WavExportService.ExportAsync(s, selected, format, wav).GetAwaiter().GetResult();
                byte[] pcm = File.ReadAllBytes(wav).Skip(44).ToArray();
                foreach (int level in new[] { 0, 5, 8 })
                {
                    string flac = NewFile("flac");
                    FlacExportService.ExportAsync(s, selected, format, level, flac).GetAwaiter().GetResult();
                    var info = new ProcessStartInfo(ffmpeg)
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                    };
                    foreach (string arg in new[] { "-nostdin", "-v", "error", "-i", flac, "-f",
                        format == WavEncoding.Pcm16 ? "s16le" : "s24le", "pipe:1" })
                        info.ArgumentList.Add(arg);
                    using var process = Process.Start(info) ?? throw new IOException("Decoder unavailable.");
                    using var decoded = new MemoryStream();
                    process.StandardOutput.BaseStream.CopyTo(decoded);
                    process.WaitForExit();
                    Check(process.ExitCode == 0 && decoded.ToArray().SequenceEqual(pcm),
                        $"FLAC PCM mismatch at compression level {level}.");
                }
            });
        }
        Run("FLAC over-range count", () =>
        {
            var s = CreatePlaybackTestSession();
            var t = new AudioTimeline(48000, 1, [new AudioSegment(s.Id, 0, 4, 4)]);
            long over = FlacExportService.ExportAsync(s, t, WavEncoding.Pcm24, 5, NewFile("flac"))
                .GetAwaiter().GetResult();
            Check(over == 2, "Incorrect clipping count.");
        });
    }
}
