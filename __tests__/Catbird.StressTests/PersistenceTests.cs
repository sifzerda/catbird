using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunPersistenceTests()
    {
        static SessionEditState Reload(RecordingSession session) =>
            new SessionEditManager().GetOrCreate(session);

        static SessionEditState Edit(RecordingSession session)
        {
            var state = Reload(session);
            state.ApplyEdit("Boost", new AudioTimeline(48000, 1,
                [new AudioSegment(session.Id, 1, 2, 2)]), new AudioEditRange(0, 2), 1);
            Check(File.Exists(session.EditsPath), "History was not saved.");
            return state;
        }

        Run("Restart with undo and redo", () =>
        {
            var s = CreatePlaybackTestSession();
            var bytes = File.ReadAllBytes(s.AudioPath);
            var a = Edit(s);
            a.MarkSaved();
            a.ApplyEdit("Delete", AudioTimeline.Empty(48000, 1), default, 0);
            a.Undo();
            var b = Reload(s);
            Check(b.CanUndo && b.CanRedo && !b.HasUnsavedEdits, "History position lost.");
            Check(b.History.Current.CursorFrame == 1 && b.History.Current.Selection.EndFrame == 2,
                "Cursor or selection lost.");
            Check(b.Undo() && b.IsOriginal && b.HasUnsavedEdits, "Original reference lost.");
            Check(b.Redo() && b.Redo() && !Reload(s).HasAudio, "Empty revision lost.");
            Check(bytes.SequenceEqual(File.ReadAllBytes(s.AudioPath)), "PCM changed.");
        });
        Run("History backup recovery", () =>
        {
            var s = CreatePlaybackTestSession();
            Edit(s).Undo();
            File.WriteAllText(s.EditsPath, "{");
            Check(Reload(s).FrameCount == 2 && Reload(s).CanUndo, "Backup not restored.");
        });
        Run("Interrupted first save", () =>
        {
            var s = CreatePlaybackTestSession();
            Edit(s);
            File.Move(s.EditsPath, s.EditsPath + ".tmp");
            Check(Reload(s).CanUndo && File.Exists(s.EditsPath), "Temp file not recovered.");
        });
        Run("Reject damaged history without overwriting", () =>
        {
            var s = CreatePlaybackTestSession();
            File.WriteAllText(s.EditsPath, "{}");
            try { Reload(s); }
            catch (InvalidDataException)
            {
                Check(File.ReadAllText(s.EditsPath) == "{}", "Damaged history overwritten.");
                return;
            }
            throw new Exception("Damaged history accepted.");
        });
        Run("New branch drops persisted redo", () =>
        {
            var s = CreatePlaybackTestSession();
            Edit(s).Undo();
            Reload(s).ApplyEdit("Delete", AudioTimeline.Empty(48000, 1), default, 0);
            Check(!Reload(s).CanRedo && !Reload(s).HasAudio, "Stale redo.");
        });
        Run("Edited project reopens with new source ID", () =>
        {
            var s = CreatePlaybackTestSession();
            Edit(s);
            var service = new ProjectFileService();
            var path = Path.Combine(TestDirectory, "edited.catbird");
            service.SaveAsync(s, path).GetAwaiter().GetResult();
            var copy = service.OpenAsync(path, TestDirectory).GetAwaiter().GetResult();
            var b = Reload(copy);
            Check(copy.Id != s.Id && b.Timeline.Segments.Single().SourceId == copy.Id &&
                !b.HasUnsavedEdits && b.CanUndo, "Invalid imported history.");
        });
        Run("Zoomed samples after restart", () =>
        {
            var s = CreatePlaybackTestSession();
            Edit(s);
            var v = new WaveformViewportService().LoadTimelineAsync(s, Reload(s).Timeline,
                0, 2, 500).GetAwaiter().GetResult() ?? throw new Exception("No viewport.");
            CheckSample(v.LeftChannel[0], 0.4f);
            CheckSample(v.RightChannel[1], 0.6f);
        });
    }
}
