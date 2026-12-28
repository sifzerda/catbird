using System.IO;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunGainTests()
    {
        double twice = 20 * Math.Log10(2);
        Run("Selected gain preserves surrounding PCM", () =>
        {
            var s = CreatePlaybackTestSession();
            var before = File.ReadAllBytes(s.AudioPath);
            var state = new SessionEditManager().GetOrCreate(s);
            GainEdit.Apply(state, new AudioEditRange(1, 3), 1, 0.3, twice);
            using var reader = new AudioTimelineReader(state.Timeline, _ => s.AudioPath);
            float[] samples = new float[4];
            Check(reader.Read(samples.AsSpan()) == 4, "Short read.");
            CheckSample(samples[0], 0.1f);
            CheckSample(samples[1], 0.4f);
            CheckSample(samples[2], 0.6f);
            CheckSample(samples[3], 0.4f);
            Check(before.SequenceEqual(File.ReadAllBytes(s.AudioPath)), "PCM changed.");
        });
        Run("Whole recording attenuation from cursor", () =>
        {
            var state = new SessionEditState(Guid.NewGuid(), 48000, 48000, 2);
            GainEdit.Apply(state, new AudioEditRange(100, 100), 100, 0.9, -twice);
            Check(Math.Abs(state.Timeline.Segments.Single().Gain - 0.5) < 1e-9, "Wrong gain.");
            Check(state.FrameCount == 48000 && state.Channels == 2, "Format changed.");
        });
        Run("Gain clipping guard and opt-in", () =>
        {
            var state = new SessionEditState(Guid.NewGuid(), 4, 48000, 1);
            bool blocked = false;
            try { GainEdit.Apply(state, default, 0, 0.9, 6); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked && !state.CanUndo, "Unsafe gain was accepted.");
            GainEdit.Apply(state, default, 0, 0.9, 6, true);
            Check(state.CanUndo, "Opt-in was ignored.");
        });
        Run("Zero gain creates no history", () =>
        {
            var state = new SessionEditState(Guid.NewGuid(), 4, 48000, 1);
            GainEdit.Apply(state, default, 0, 0.4, 0);
            Check(state.IsOriginal && !state.HasUnsavedEdits && !state.CanUndo, "No-op persisted.");
        });
        Run("Gain undo restores pre-edit selection after restart", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var range = new AudioEditRange(1, 3);
            GainEdit.Apply(state, range, 2, 0.3, 3);
            var copy = new SessionEditManager().GetOrCreate(s);
            Check(copy.Undo() && copy.IsOriginal && !copy.HasUnsavedEdits, "Undo failed.");
            Check(copy.History.Current.Selection == range && copy.History.Current.CursorFrame == 2,
                "Selection or cursor lost.");
            Check(copy.Redo() && copy.HasUnsavedEdits, "Redo failed.");
        });
        Run("Reject silent and invalid gain inputs", () =>
        {
            int rejected = 0;
            foreach (var db in new[] { double.NaN, double.PositiveInfinity, 61.0, -61.0 })
            {
                try { GainEdit.CheckGain(0.1, db, true); }
                catch (ArgumentOutOfRangeException) { rejected++; }
            }
            try { GainEdit.CheckGain(0, 1, false); }
            catch (InvalidOperationException) { rejected++; }
            Check(rejected == 5, "Invalid gain or silent audio accepted.");
        });
    }
}
