using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services;
using Catbird.Services.Audio.Editing;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunTrimTests()
    {
        static SessionEditState LoadTrim(RecordingSession recording) =>
            new SessionEditManager().GetOrCreate(recording);

        static void VerifyTrim(RecordingSession recording, SessionEditState state, params float[] expected)
        {
            Check(state.FrameCount == expected.Length, "Unexpected trim length.");
            using var provider = new SessionWaveProvider(recording, state.Timeline);
            float[] actual = new float[expected.Length];
            Check(provider.Read(MemoryMarshal.AsBytes(actual.AsSpan())) == actual.Length * 4, "Short trim.");
            for (int i = 0; i < expected.Length; i++) CheckSample(actual[i], expected[i]);
        }

        var middle = new AudioEditRange(1, 3);
        Run("Trim preserves PCM and clipboard", () =>
        {
            var s = CreatePlaybackTestSession();
            var before = File.ReadAllBytes(s.AudioPath);
            var state = LoadTrim(s);
            var clip = new TimelineClipboard();
            clip.Copy(state, new AudioEditRange(3, 4));
            Check(TimelineClipboard.TrimToSelection(state, middle, 2), "Trim was skipped.");
            VerifyTrim(s, state, .2f, .3f);
            Check(state.History.Current.Selection.IsEmpty && state.History.Current.CursorFrame == 0,
                "Trim should clear the selection and rewind.");
            clip.Paste(state, default, 2);
            VerifyTrim(s, state, .2f, .3f, .4f);
            Check(s.FrameCount == 4 && before.SequenceEqual(File.ReadAllBytes(s.AudioPath)), "Source changed.");
        });

        Run("Trim survives restart with undo and redo", () =>
        {
            var s = CreatePlaybackTestSession();
            TimelineClipboard.TrimToSelection(LoadTrim(s), middle, 2);
            var state = LoadTrim(s);
            Check(state.UndoCount == 1 && state.Undo() && state.IsOriginal, "Missing undo.");
            Check(state.History.Current.Selection == middle && state.History.Current.CursorFrame == 2,
                "Pre-trim selection or cursor lost.");
            VerifyTrim(s, state, .1f, .2f, .3f, .4f);
            Check(state.Redo(), "Missing redo.");
            VerifyTrim(s, state, .2f, .3f);
        });

        Run("Trim retains gain across a segment boundary", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = LoadTrim(s);
            GainEdit.Apply(state, middle, 1, .3, 20 * Math.Log10(2));
            TimelineClipboard.TrimToSelection(state, new AudioEditRange(1, 4), 1);
            VerifyTrim(s, state, .4f, .6f, .4f);
        });

        Run("Trim ignores empty and full selections", () =>
        {
            var state = new SessionEditState(Guid.NewGuid(), 4, 48000, 2);
            Check(!TimelineClipboard.TrimToSelection(state, default, 0), "Empty trim.");
            Check(!TimelineClipboard.TrimToSelection(state, AudioEditRange.Full(4), 0), "Full trim.");
            Check(!state.CanUndo && !state.HasUnsavedEdits, "No-op changed history.");
        });

        Run("Trim final stereo frame of two-hour recording", () =>
        {
            const long frames = 48000L * 7200;
            var state = new SessionEditState(Guid.NewGuid(), frames, 48000, 2);
            TimelineClipboard.TrimToSelection(state, new AudioEditRange(frames - 1, frames), frames);
            Check(state.FrameCount == 1 && state.Channels == 2 &&
                state.Timeline.Segments.Single().StartFrame == frames - 1, "Last frame lost.");
        });

        Run("Trim pasted audio and reopen project", () =>
        {
            var a = CreatePlaybackTestSession();
            var b = CreatePlaybackTestSession();
            var state = LoadTrim(b);
            var clip = new TimelineClipboard();
            clip.Copy(LoadTrim(a), middle);
            clip.PasteFromAsync(a, b, state, default, 1).GetAwaiter().GetResult();
            TimelineClipboard.TrimToSelection(state, new AudioEditRange(0, 3), 1);
            var service = new ProjectFileService();
            string file = Path.Combine(TestDirectory, "trimmed.catbird");
            service.SaveAsync(b, file).GetAwaiter().GetResult();
            var reopened = service.OpenAsync(file, TestDirectory).GetAwaiter().GetResult();
            var loaded = LoadTrim(reopened);
            VerifyTrim(reopened, loaded, .1f, .2f, .3f);
            Check(loaded.Undo(), "Project history missing.");
            VerifyTrim(reopened, loaded, .1f, .2f, .3f, .2f, .3f, .4f);
        });
    }
}
