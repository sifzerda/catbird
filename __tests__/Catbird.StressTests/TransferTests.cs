using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Editing;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunTransferTests()
    {
        static SessionEditState Load(RecordingSession s) => new SessionEditManager().GetOrCreate(s);
        static RecordingSession Stereo()
        {
            var m = new RecordingSessionMetadata { Channels = 2, SampleRate = 48000, FrameCount = 2 };
            var folder = Directory.CreateDirectory(Path.Combine(TestDirectory, m.Id.ToString("N")));
            var s = new RecordingSession(m, folder.FullName);
            using var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, 2));
            writer.Write(new float[] { 0.2f, 0.6f, -0.4f, 0.2f });
            return s;
        }
        static void VerifyTransfer(RecordingSession s, params float[] expected)
        {
            var state = Load(s);
            Check(state.FrameCount * s.Channels == expected.Length, "Wrong transfer length.");
            using var provider = new SessionWaveProvider(s, state.Timeline);
            var values = new float[expected.Length];
            Check(provider.Read(MemoryMarshal.AsBytes(values.AsSpan())) == values.Length * 4, "Short transfer.");
            for (int i = 0; i < values.Length; i++) CheckSample(values[i], expected[i]);
        }
        static void ReplaceAll(RecordingSession a, RecordingSession b)
        {
            var clip = new TimelineClipboard();
            clip.Copy(Load(a), AudioEditRange.Full(a.FrameCount));
            clip.PasteFromAsync(a, b, Load(b), AudioEditRange.Full(b.FrameCount), 0).GetAwaiter().GetResult();
        }

        Run("Transfer survives source removal and restart", () =>
        {
            var a = CreatePlaybackTestSession();
            var b = CreatePlaybackTestSession();
            var source = Load(a);
            var destination = Load(b);
            var clip = new TimelineClipboard();
            var range = new AudioEditRange(1, 3);
            GainEdit.Apply(source, range, 1, 0.3, 20 * Math.Log10(2));
            clip.Remove(source, range, 1, true);
            byte[] original = File.ReadAllBytes(b.AudioPath);
            clip.PasteFromAsync(a, b, destination, default, 1).GetAwaiter().GetResult();
            clip.Release(a.Id);
            File.Delete(a.AudioPath);
            VerifyTransfer(b, .1f, .4f, .6f, .2f, .3f, .4f);
            Check(original.SequenceEqual(File.ReadAllBytes(b.AudioPath)), "Destination PCM changed.");
            var restored = Load(b);
            Check(restored.Undo() && restored.IsOriginal && restored.Redo(), "History mismatch.");
            var levels = new AudioAnalysisService().AnalyseTimelineAsync(b, restored.Timeline).GetAwaiter().GetResult();
            CheckSample(levels.Peak, .6f);
            var waveform = new WaveformDataService().LoadTimelineAsync(b, restored.Timeline).GetAwaiter().GetResult();
            CheckSample((float)waveform.MaximumAmplitude, .6f);
        });
        Run("Mono transfer into stereo", () =>
        {
            var b = Stereo();
            ReplaceAll(CreatePlaybackTestSession(), b);
            VerifyTransfer(b, .1f, .1f, .2f, .2f, .3f, .3f, .4f, .4f);
        });
        Run("Stereo transfer into mono", () =>
        {
            var b = CreatePlaybackTestSession();
            ReplaceAll(Stereo(), b);
            VerifyTransfer(b, .4f, -.1f);
        });
        Run("Embedded project clips survive relocation", () =>
        {
            var a = Stereo();
            var b = Stereo();
            ReplaceAll(a, b);
            var project = new ProjectFileService();
            string path = Path.Combine(TestDirectory, "transfer.catbird");
            project.SaveAsync(b, path).GetAwaiter().GetResult();
            File.Delete(a.AudioPath);
            File.Delete(Directory.GetFiles(b.SessionDirectory, "clip-*.pcm").Single());
            var reopened = project.OpenAsync(path, TestDirectory).GetAwaiter().GetResult();
            VerifyTransfer(reopened, .2f, .6f, -.4f, .2f);
        });
        Run("Missing transferred clip is reported", () =>
        {
            var b = CreatePlaybackTestSession();
            ReplaceAll(Stereo(), b);
            File.Delete(Directory.GetFiles(b.SessionDirectory, "clip-*.pcm").Single());
            try { Load(b); }
            catch (IOException) { return; }
            throw new Exception("Missing clip ignored.");
        });
        Run("Cancelled transfer leaves no audio files", () =>
        {
            var a = CreatePlaybackTestSession();
            var b = CreatePlaybackTestSession();
            var clip = new TimelineClipboard();
            clip.Copy(Load(a), AudioEditRange.Full(4));
            try { clip.PasteFromAsync(a, b, Load(b), default, 0, new CancellationToken(true)).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                Check(!Load(b).CanUndo && Directory.GetFiles(b.SessionDirectory, "clip-*.pcm").Length == 0,
                    "Cancelled transfer changed destination.");
                return;
            }
            throw new Exception("Transfer did not cancel.");
        });
        Run("Reject incompatible sample rates", () =>
        {
            var a = CreatePlaybackTestSession();
            var b = CreatePlaybackTestSession();
            b.SampleRate = 44100;
            try { ReplaceAll(a, b); }
            catch (InvalidOperationException)
            {
                Check(!Load(b).CanUndo && Directory.GetFiles(b.SessionDirectory, "clip-*.pcm").Length == 0,
                    "Mismatch modified destination.");
                return;
            }
            throw new Exception("Unexpected resampling.");
        });
    }
}
