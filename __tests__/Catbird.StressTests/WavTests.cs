using System.IO;
using System.Text;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunWavTests()
    {
        static string Output() => Path.Combine(TestDirectory, Guid.NewGuid().ToString("N") + ".wav");
        static AudioTimeline Source(RecordingSession s) =>
            AudioTimeline.FromRecording(s.Id, s.FrameCount, s.SampleRate, s.Channels);
        static byte[] Render(RecordingSession s, AudioTimeline t, WavEncoding format)
        {
            string name = Output();
            var result = WavExportService.ExportAsync(s, t, format, name).GetAwaiter().GetResult();
            var data = File.ReadAllBytes(name);
            Check(result.Layout.FileBytes == data.Length && BitConverter.ToUInt32(data, 4) == data.Length - 8,
                "Invalid RIFF length.");
            Check(Encoding.ASCII.GetString(data, 0, 4) == "RIFF" && Encoding.ASCII.GetString(data, 8, 4) == "WAVE",
                "Wrong file type.");
            return data;
        }

        Run("WAV and MP3 reject session destinations before encoding", () =>
        {
            var meta = new RecordingSessionMetadata { FrameCount = 2, Channels = 2, SampleRate = 44100 };
            string dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N"))).FullName;
            var session = new RecordingSession(meta, dir);
            var timeline = Source(session);
            foreach (string extension in new[] { ".wav", ".mp3" })
            {
                string path = Path.Combine(dir, "child", "..", "inside" + extension);
                bool rejected = false;
                try
                {
                    if (extension == ".wav") _ = WavExportService.ExportAsync(session, timeline, WavEncoding.Pcm16, path);
                    else _ = Mp3ExportService.ExportAsync(session, timeline, 192, path);
                }
                catch (IOException) { rejected = true; }
                Check(rejected, "Expected synchronous session path rejection");
            }
        });

        Run("Repeated preference writes replace content and clean up", () =>
        {
            string dir = Path.Combine(TestDirectory, "preference-replacement");
            string path = Path.Combine(dir, "name.txt");
            Catbird.Services.RecordingNames.Save(path, "Long original name");
            Catbird.Services.RecordingNames.Save(path, "  Take  ");
            Check(File.ReadAllText(path) == "Take" && Directory.GetFiles(dir).Length == 1, "Replacement failed");
            try { Catbird.Services.RecordingNames.Save(dir, "Invalid"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Check(!Directory.EnumerateFiles(TestDirectory, ".catbird-*.tmp").Any(), "Temporary file leaked");
                return;
            }
            throw new InvalidOperationException("Overwrote a directory");
        });

        foreach (var format in new[] { WavEncoding.Pcm16, WavEncoding.Pcm24, WavEncoding.Float32 })
        {
            Run($"WAV {format} full block and short tail", () =>
            {
                const int frames = 16385;
                var meta = new RecordingSessionMetadata { FrameCount = frames, Channels = 2, SampleRate = 48000 };
                var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N")));
                var s = new RecordingSession(meta, dir.FullName);
                var samples = new float[frames * 2];
                samples[^4] = .5f;
                samples[^3] = -.5f;
                samples[^2] = 1.25f;
                samples[^1] = -1.25f;
                using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, 2)))
                    writer.Write(samples);
                var result = Render(s, Source(s), format);
                int width = (int)format / 8;
                int header = width == 4 ? 58 : 44;
                Check(result.Length == header + samples.Length * width, "Incorrect final block size");
                using var expected = new MemoryStream();
                using var binary = new BinaryWriter(expected);
                foreach (float sample in samples)
                {
                    if (width == 4) binary.Write(sample);
                    else
                    {
                        int scale = 1 << (width * 8 - 1);
                        int value = Math.Clamp((int)(sample * scale), -scale, scale - 1);
                        binary.Write(BitConverter.GetBytes(value), 0, width);
                    }
                }
                Check(result.AsSpan(header).SequenceEqual(expected.ToArray()), "PCM mismatch at block boundary");
            });
        }

        Run("WAV 16-bit stereo ordering and signed endpoints", () =>
        {
            var meta = new RecordingSessionMetadata { FrameCount = 2, Channels = 2, SampleRate = 44100 };
            var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N")));
            var s = new RecordingSession(meta, dir.FullName);
            using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(44100, 2)))
                writer.Write(new float[] { -1, 1, -.5f, .5f });
            var data = Render(s, Source(s), WavEncoding.Pcm16);
            Check(data.Length == 52 && BitConverter.ToUInt16(data, 22) == 2 &&
                BitConverter.ToInt32(data, 24) == 44100 && BitConverter.ToUInt16(data, 34) == 16,
                "Incorrect PCM header.");
            Check(data.Skip(44).SequenceEqual(new byte[] { 0,128,255,127,0,192,0,64 }), "Channel order or scale.");
        });
        Run("WAV 24-bit mono selection and padding", () =>
        {
            var s = CreatePlaybackTestSession();
            var data = Render(s, Source(s).Slice(new AudioEditRange(1, 2)), WavEncoding.Pcm24);
            Check(data.Length == 48 && BitConverter.ToInt32(data, 40) == 3 && data[47] == 0, "Bad padding.");
            Check(data[44] == 0x9A && data[45] == 0x99 && data[46] == 0x19, "Incorrect 24-bit sample.");
        });
        Run("WAV float retains edited over-range samples", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            GainEdit.Apply(state, default, 0, .4, 20 * Math.Log10(4), true);
            var data = Render(s, state.Timeline, WavEncoding.Float32);
            Check(BitConverter.ToUInt16(data, 20) == 3 && BitConverter.ToInt32(data, 46) == 4, "Missing float fact.");
            CheckSample(BitConverter.ToSingle(data, 70), 1.6f);
            Check(state.HasUnsavedEdits && state.CanUndo, "Export changed edit history.");
        });
        Run("WAV integer clipping report", () =>
        {
            var s = CreatePlaybackTestSession();
            var t = new AudioTimeline(48000, 1, [new AudioSegment(s.Id, 0, 4, 4)]);
            string path = Output();
            var result = WavExportService.ExportAsync(s, t, WavEncoding.Pcm24, path).GetAwaiter().GetResult();
            Check(result.OverRange == 2 && File.ReadAllBytes(path).TakeLast(3).SequenceEqual(new byte[] {255,255,127}),
                "Clipping count or saturation wrong.");
        });
        Run("WAV cancellation preserves destination", () =>
        {
            var s = CreatePlaybackTestSession();
            string path = Output();
            File.WriteAllText(path, "original");
            try
            {
                WavExportService.ExportAsync(s, Source(s), WavEncoding.Pcm16, path, true,
                    cancellationToken: new CancellationToken(true)).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Check(File.ReadAllText(path) == "original", "Cancelled export replaced destination.");
                return;
            }
            throw new Exception("Cancellation ignored.");
        });
        Run("WAV invalid sample preserves existing file", () =>
        {
            var s = CreatePlaybackTestSession();
            using (var file = File.OpenWrite(s.AudioPath)) file.Write(BitConverter.GetBytes(float.NaN));
            string path = Output();
            File.WriteAllText(path, "original");
            try { WavExportService.ExportAsync(s, Source(s), WavEncoding.Pcm16, path, true).GetAwaiter().GetResult(); }
            catch (InvalidDataException)
            {
                Check(File.ReadAllText(path) == "original", "Failed export replaced destination.");
                Check(!Directory.EnumerateFiles(TestDirectory, ".catbird-*.tmp").Any(), "Temporary file leaked.");
                return;
            }
            throw new Exception("Invalid sample accepted.");
        });
        Run("WAV long-session RF64 size calculation", () =>
        {
            var regular = WavExportService.Describe(48000L * 7200, 2, WavEncoding.Pcm24);
            var large = WavExportService.Describe(96000L * 7200, 2, WavEncoding.Float32);
            Check(!regular.Rf64 && regular.FileBytes == 2073600044L, "Wrong standard WAV size.");
            Check(large.Rf64 && large.FileBytes == 5529600094L, "Wrong RF64 size.");
        });
        Run("WAV exported timeline includes transferred and trimmed audio", () =>
        {
            var a = CreatePlaybackTestSession();
            var b = CreatePlaybackTestSession();
            var target = new SessionEditManager().GetOrCreate(b);
            var clip = new TimelineClipboard();
            clip.Copy(new SessionEditManager().GetOrCreate(a), new AudioEditRange(2, 4));
            clip.PasteFromAsync(a, b, target, default, 0).GetAwaiter().GetResult();
            TimelineClipboard.TrimToSelection(target, new AudioEditRange(1, 3), 0);
            var data = Render(b, target.Timeline, WavEncoding.Float32);
            Check(data.Length == 66, "Unexpected export duration.");
            CheckSample(BitConverter.ToSingle(data, 58), .4f);
            CheckSample(BitConverter.ToSingle(data, 62), .1f);
        });
    }
}
