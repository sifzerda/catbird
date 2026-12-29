using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunMp3Tests()
    {
        static string Output() => Path.Combine(TestDirectory, $"MP3 test {Guid.NewGuid():N}.mp3");
        static AudioTimeline TimelineFor(RecordingSession s) =>
            AudioTimeline.FromRecording(s.Id, s.FrameCount, s.SampleRate, s.Channels);

        Run("MP3 two-hour estimate", () =>
        {
            Check(Mp3ExportService.EstimateBytes(TimeSpan.FromHours(2), 320) == 288000000, "Estimate mismatch.");
            Check(Mp3ExportService.OutputRate(96000) == 48000 && Mp3ExportService.OutputRate(88200) == 44100,
                "Output rate mismatch.");
        });
        Run("MP3 rejects invalid bitrate", () =>
        {
            var s = CreatePlaybackTestSession();
            try { Mp3ExportService.ExportAsync(s, TimelineFor(s), 500, Output()).GetAwaiter().GetResult(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Invalid bitrate accepted.");
        });
        Run("MP3 cancellation protects destination", () =>
        {
            var s = CreatePlaybackTestSession();
            string file = Output();
            File.WriteAllText(file, "original");
            try
            {
                Mp3ExportService.ExportAsync(s, TimelineFor(s), 192, file, true,
                    cancellationToken: new CancellationToken(true)).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Check(File.ReadAllText(file) == "original", "File changed.");
                return;
            }
            throw new Exception("Cancellation ignored.");
        });
        if (Mp3ExportService.FindEncoder() == null)
        {
            Console.WriteLine("[SKIP] MP3 encoding checks require ffmpeg.exe with libmp3lame.");
            return;
        }
        Run("MP3 encode selected stereo audio with rate conversion", () =>
        {
            var meta = new RecordingSessionMetadata { SampleRate = 96000, Channels = 2, FrameCount = 192000 };
            var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N")));
            var s = new RecordingSession(meta, dir.FullName);
            using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(96000, 2)))
            {
                var samples = new float[384000];
                for (int i = 0; i < 192000; i++)
                    samples[2*i] = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 96000));
                writer.Write(samples);
            }
            var selected = TimelineFor(s).Slice(new AudioEditRange(48000, 144000));
            foreach (int rate in new[] { 128, 320 })
            {
                var path = Output();
                Mp3ExportService.ExportAsync(s, selected, rate, path).GetAwaiter().GetResult();
                var bytes = File.ReadAllBytes(path);
                Check(Math.Abs(bytes.Length - rate * 125) < 4000, "Unexpected MP3 size.");
                int index = 0;
                if (bytes[0] == 'I' && bytes[1] == 'D' && bytes[2] == '3')
                    index = 10 + (bytes[6] << 21) + (bytes[7] << 14) + (bytes[8] << 7) + bytes[9];
                Check(bytes[index] == 255 && (bytes[index+1] & 254) == 250, "Missing MPEG-1 Layer III frame.");
                Check((bytes[index+2] >> 4) == (rate == 128 ? 9 : 14), "Wrong bitrate.");
                Check((bytes[index+2] & 12) == 4 && (bytes[index+3] >> 6) != 3, "Expected 48 kHz stereo.");
            }
        });
        Run("MP3 mono over-range count", () =>
        {
            var s = CreatePlaybackTestSession();
            var t = new AudioTimeline(48000, 1, [new AudioSegment(s.Id, 0, 4, 4)]);
            long clipped = Mp3ExportService.ExportAsync(s, t, 192, Output()).GetAwaiter().GetResult();
            Check(clipped == 2, "Incorrect over-range count.");
        });
    }
}
