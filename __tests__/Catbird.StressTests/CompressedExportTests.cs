using System.Diagnostics;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunCompressedExportTests()
    {
        static string NewFile(string ext) => Path.Combine(TestDirectory, $"Codec test {Guid.NewGuid():N}.{ext}");
        static AudioTimeline Original(RecordingSession s) =>
            AudioTimeline.FromRecording(s.Id, s.FrameCount, s.SampleRate, s.Channels);

        Run("WMA rejects unsupported bitrate", () =>
        {
            var s = CreatePlaybackTestSession();
            try { CompressedExportService.ExportAsync(s, Original(s), CompressedFormat.Wma, 320, NewFile("wma")).GetAwaiter().GetResult(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Invalid WMA bitrate accepted.");
        });

        Run("M4A cancellation preserves target", () =>
        {
            var s = CreatePlaybackTestSession();
            string path = NewFile("m4a");
            File.WriteAllText(path, "original");
            try
            {
                CompressedExportService.ExportAsync(s, Original(s), CompressedFormat.M4a, 128, path, true,
                    cancellationToken: new CancellationToken(true)).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Check(File.ReadAllText(path) == "original", "Destination changed.");
                return;
            }
            throw new Exception("Expected cancellation.");
        });

        string? encoder = Mp3ExportService.FindEncoder();
        if (encoder == null)
        {
            Console.WriteLine("[SKIP] AAC, M4A and WMA decoding requires FFmpeg.");
            return;
        }
        foreach (var format in Enum.GetValues<CompressedFormat>())
        {
            Run($"{format} stereo selection round trip", () =>
            {
                var meta = new RecordingSessionMetadata { FrameCount = 192000, SampleRate = 96000, Channels = 2 };
                string folder = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N"))).FullName;
                var s = new RecordingSession(meta, folder);
                var audio = new float[384000];
                for (int i = 48000; i < 144000; i++)
                {
                    audio[i * 2] = (float)Math.Sin(i * Math.PI * 880 / 96000) * .4f;
                    audio[i * 2 + 1] = (float)Math.Sin(i * Math.PI * 1760 / 96000) * .3f;
                }
                using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(96000, 2))) writer.Write(audio);
                var selected = Original(s).Slice(new AudioEditRange(48000, 144000));
                string path = NewFile(CompressedExportService.Extension(format)[1..]);
                CompressedExportService.ExportAsync(s, selected, format,
                    CompressedExportService.DefaultBitrate(format, 2), path).GetAwaiter().GetResult();
                var info = new ProcessStartInfo(encoder)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                };
                foreach (string arg in new[] { "-nostdin", "-v", "error", "-i", path, "-f", "f32le", "pipe:1" })
                    info.ArgumentList.Add(arg);
                using var process = Process.Start(info) ?? throw new IOException("Decoder unavailable.");
                using var decoded = new MemoryStream();
                process.StandardOutput.BaseStream.CopyTo(decoded);
                process.WaitForExit();
                Check(process.ExitCode == 0 && Math.Abs(decoded.Length / 8 - 48000) < 4096, "Incorrect selection duration.");
                byte[] bytes = decoded.ToArray();
                for (int channel = 0; channel < 2; channel++)
                {
                    double energy = 0;
                    for (int i = channel * 4; i < bytes.Length; i += 8)
                    {
                        float sample = BitConverter.ToSingle(bytes, i);
                        energy += sample * sample;
                    }
                    Check(energy > 100 && double.IsFinite(energy), "Silent or invalid output.");
                }
            });
        }
    }
}
