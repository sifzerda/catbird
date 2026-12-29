using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunRegressionMatrix()
    {
        foreach (int tail in Enumerable.Range(1, 7))
            Run($"Recovery preserves {tail} trailing stereo bytes", () =>
            {
                var s = RegressionSession(2, 2);
                var data = Enumerable.Range(0, 32 + tail).Select(i => (byte)i).ToArray();
                File.WriteAllBytes(s.AudioPath, data);
                s.RequiresRecovery = true;
                var result = new RecordingRecoveryService().Inspect(s);
                Check(result is { Recovered: true, RequiresAttention: true } &&
                    result.IncompleteBytes == tail && result.RecoveredFrameCount == 4, "Partial frame counted");
                Check(s.FrameCount == 4 && s.RequiresRecovery && s.HasUnsavedChanges, "Recovery flag lost");
                Check(File.ReadAllBytes(s.AudioPath).SequenceEqual(data), "Recovery changed PCM");
            });

        Run("Missing recording remains flagged without creating PCM", () =>
        {
            var s = RegressionSession(2, 8);
            var result = new RecordingRecoveryService().Inspect(s);
            Check(result is { Recovered: false, RequiresAttention: true } && s.RequiresRecovery &&
                !File.Exists(s.AudioPath), "Missing audio was accepted");
        });
        Run("Short recording keeps expected frame count for recovery", () =>
        {
            var s = RegressionSession(2, 8);
            File.WriteAllBytes(s.AudioPath, new byte[56]);
            var result = new RecordingRecoveryService().Inspect(s);
            Check(result is { Recovered: false, RequiresAttention: true } &&
                s.FrameCount == 8 && new FileInfo(s.AudioPath).Length == 56, "Truncation hidden");
        });
        Run("Clean recovery clamps cursor and is idempotent", () =>
        {
            var s = RegressionSession(1, 0);
            File.WriteAllBytes(s.AudioPath, new byte[480 * sizeof(float)]);
            s.RequiresRecovery = true;
            s.CurrentPosition = TimeSpan.FromSeconds(4);
            var recovery = new RecordingRecoveryService();
            Check(recovery.Inspect(s) is { Recovered: true, RequiresAttention: false }, "Expected recovery");
            Check(s.CurrentPosition == TimeSpan.FromMilliseconds(10) && s.FrameCount == 480 &&
                recovery.Inspect(s) == null, "Recovery repeated or cursor out of range");
        });

        foreach (int channels in new[] { 1, 2 })
        {
            Run($"Seeded timeline edits and uneven reads, {channels} ch", () => VerifyEdits(channels));
            foreach (var encoding in new[] { WavEncoding.Pcm16, WavEncoding.Pcm24, WavEncoding.Float32 })
                Run($"RIFF to RF64 boundary, {encoding}, {channels} ch", () =>
                {
                    int frameBytes = channels * ((int)encoding / 8);
                    int header = encoding == WavEncoding.Float32 ? 58 : 44;
                    // The RIFF chunk length excludes its first eight bytes and must be even.
                    long last = (uint.MaxValue - 1L - (header - 8)) / frameBytes;
                    var small = WavExportService.Describe(last, channels, encoding);
                    var large = WavExportService.Describe(last + 1, channels, encoding);
                    Check(!small.Rf64 && small.FileBytes - 8 < uint.MaxValue &&
                        small.DataBytes == last * frameBytes, "Early RF64 transition");
                    Check(large.Rf64 && large.DataBytes == small.DataBytes + frameBytes &&
                        large.FileBytes == header + 36 + large.DataBytes + (large.DataBytes & 1), "RF64 size or padding");
                });
        }

        Run("Cancelled project save preserves project and backup history", () =>
        {
            var service = new ProjectFileService();
            var s = CreatePlaybackTestSession();
            string path = Path.Combine(TestDirectory, $"{Guid.NewGuid():N}.catbird");
            service.SaveAsync(s, path).GetAwaiter().GetResult();
            byte[] original = File.ReadAllBytes(path);
            bool cancelled = false;
            try { service.SaveAsync(s, path, new CancellationToken(true)).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && original.SequenceEqual(File.ReadAllBytes(path)), "Cancelled save replaced project");
            Check(!Directory.Exists(ProjectBackups.Folder(path)) &&
                !Directory.EnumerateFiles(TestDirectory, Path.GetFileName(path) + ".*.tmp").Any(), "Save residue");
        });
        Run("Damaged project backup creates no recording", () =>
        {
            string path = Path.Combine(TestDirectory, $"{Guid.NewGuid():N}.cbbackup");
            string folder = Directory.CreateDirectory(Path.Combine(TestDirectory, Guid.NewGuid().ToString("N"))).FullName;
            File.WriteAllText(path, "invalid archive");
            bool refused = false;
            try { ProjectBackups.RestoreAsync(path, folder).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { refused = true; }
            Check(refused && !Directory.EnumerateFileSystemEntries(folder).Any() &&
                File.ReadAllText(path) == "invalid archive", "Damaged restore left data");
        });
    }

    private static RecordingSession RegressionSession(int channels, int frames)
    {
        var metadata = new RecordingSessionMetadata { Name = "Regression", Channels = channels,
            SampleRate = 48000, FrameCount = frames, BitsPerSample = 32 };
        var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, metadata.Id.ToString("N")));
        return new RecordingSession(metadata, dir.FullName);
    }

    private static void VerifyEdits(int channels)
    {
        const int frames = 257;
        var s = RegressionSession(channels, frames);
        float[] original = Enumerable.Range(0, frames * channels).Select(i => (i - 255) / 512f).ToArray();
        using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, channels)))
            writer.Write(original);
        byte[] source = File.ReadAllBytes(s.AudioPath);
        var expected = original.ToList();
        var timeline = AudioTimeline.FromRecording(s.Id, frames, 48000, channels);
        var random = new Random(1310 + channels);
        for (int step = 0; step < 100; step++)
        {
            int length = expected.Count / channels;
            int at = random.Next(length + 1);
            int remove = Math.Min(length - at, random.Next(12));
            int insert = step % 4 == 0 ? 0 : random.Next(1, 15);
            int start = random.Next(frames - insert + 1);
            float gain = step % 3 == 0 ? .5f : 1f;
            var part = insert == 0 ? AudioTimeline.Empty(48000, channels) :
                new AudioTimeline(48000, channels, [new AudioSegment(s.Id, start, insert, gain)]);
            timeline = timeline.Replace(new AudioEditRange(at, at + remove), part);
            expected.RemoveRange(at * channels, remove * channels);
            expected.InsertRange(at * channels, original.Skip(start * channels).Take(insert * channels).Select(x => x * gain));
            Check(timeline.TotalFrames == expected.Count / channels, $"Length at edit {step}");
            if (step % 10 != 9) continue;
            using var reader = new AudioTimelineReader(timeline, _ => s.AudioPath);
            float[] buffer = new float[17 * channels];
            int offset = 0;
            while (offset < expected.Count)
            {
                int count = reader.Read(buffer.AsSpan(0, random.Next(1, 18) * channels));
                Check(count > 0 && count % channels == 0 && offset + count <= expected.Count, "Invalid read");
                for (int i = 0; i < count; i++)
                    if (buffer[i] != expected[offset + i])
                        throw new InvalidDataException($"Edit {step}, sample {offset + i} differs");
                offset += count;
            }
            Check(reader.EndOfStream && reader.Read(buffer) == 0, "Unexpected trailing audio");
        }
        Check(File.ReadAllBytes(s.AudioPath).SequenceEqual(source), "Edits changed original PCM");
    }
}
