using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunClipboardTests()
    {
        static void Verify(RecordingSession s, SessionEditState state, params float[] expected)
        {
            Check(state.FrameCount == expected.Length, "Incorrect timeline length.");
            using var reader = new AudioTimelineReader(state.Timeline, _ => s.AudioPath);
            var samples = new float[expected.Length];
            Check(reader.Read(samples.AsSpan()) == expected.Length, "Short read.");
            for (int i = 0; i < samples.Length; i++) CheckSample(samples[i], expected[i]);
        }

        var middle = new AudioEditRange(1, 3);
        Run("Copy preserves history and source", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var clip = new TimelineClipboard();
            clip.Copy(state, middle);
            Check(clip.FrameCount == 2 && !state.HasUnsavedEdits && !state.CanUndo, "Copy changed history.");
            Verify(s, state, 0.1f, 0.2f, 0.3f, 0.4f);
        });
        Run("Cut and paste at cursor", () =>
        {
            var s = CreatePlaybackTestSession();
            var original = File.ReadAllBytes(s.AudioPath);
            var state = new SessionEditManager().GetOrCreate(s);
            var clip = new TimelineClipboard();
            clip.Remove(state, middle, 2, true);
            Verify(s, state, 0.1f, 0.4f);
            Check(state.History.Current.CursorFrame == 1 && state.History.Current.Selection.IsEmpty,
                "Cut did not collapse selection.");
            clip.Paste(state, default, 2);
            Verify(s, state, 0.1f, 0.4f, 0.2f, 0.3f);
            Check(state.History.Current.Selection == new AudioEditRange(2, 4), "Paste selection wrong.");
            Check(original.SequenceEqual(File.ReadAllBytes(s.AudioPath)), "Source changed.");
        });
        Run("Delete retains previous clipboard", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var clip = new TimelineClipboard();
            clip.Copy(state, new AudioEditRange(3, 4));
            clip.Remove(state, middle, 1, false);
            clip.Paste(state, default, 0);
            Verify(s, state, 0.4f, 0.1f, 0.4f);
        });
        Run("Paste replaces region and preserves copied gain", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var clip = new TimelineClipboard();
            GainEdit.Apply(state, middle, 1, 0.3, 20 * Math.Log10(2));
            clip.Copy(state, middle);
            state.Undo();
            clip.Paste(state, new AudioEditRange(0, 1), 0);
            Verify(s, state, 0.4f, 0.6f, 0.2f, 0.3f, 0.4f);
            Check(!state.CanRedo, "Stale branch.");
        });
        Run("Cut all and paste into empty timeline", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var clip = new TimelineClipboard();
            clip.Remove(state, AudioEditRange.Full(4), 0, true);
            Check(!state.HasAudio && clip.CanPaste(state), "Empty timeline inaccessible.");
            clip.Paste(state, default, 0);
            Verify(s, state, 0.1f, 0.2f, 0.3f, 0.4f);
        });
        Run("Restart restores deletion and undo selection", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            new TimelineClipboard().Remove(state, middle, 2, false);
            var restored = new SessionEditManager().GetOrCreate(s);
            Verify(s, restored, 0.1f, 0.4f);
            Check(restored.Undo() && restored.IsOriginal && restored.History.Current.Selection == middle &&
                restored.History.Current.CursorFrame == 2, "Undo lost original view.");
            Check(restored.Redo(), "Redo failed.");
            Verify(s, restored, 0.1f, 0.4f);
        });
        Run("Reject empty cuts and foreign clipboard", () =>
        {
            var a = new SessionEditState(Guid.NewGuid(), 4, 48000, 1);
            var b = new SessionEditState(Guid.NewGuid(), 4, 48000, 1);
            var clip = new TimelineClipboard();
            clip.Copy(a, middle);
            int rejected = 0;
            try { clip.Remove(a, default, 0, true); } catch (InvalidOperationException) { rejected++; }
            try { clip.Paste(b, default, 0); } catch (InvalidOperationException) { rejected++; }
            Check(rejected == 2 && clip.CanPaste(a) && !b.CanUndo && !a.CanUndo, "Invalid edit accepted.");
            clip.Release(a.SessionId);
            Check(!clip.CanPaste(a), "Discarded source retained.");
        });
        Run("Two-hour stereo clipboard without PCM copies", () =>
        {
            const long frames = 48000L * 7200;
            var state = new SessionEditState(Guid.NewGuid(), frames, 48000, 2);
            var clip = new TimelineClipboard();
            clip.Copy(state, AudioEditRange.Full(frames));
            clip.Paste(state, default, frames);
            Check(state.FrameCount == frames * 2 && state.Timeline.SegmentCount == 2 &&
                state.Channels == 2, "Long paste failed.");
        });
    }
}
