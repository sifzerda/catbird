using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunEditingTests()
    {
        Run("Editing timeline creation", TestTimelineCreation);
        Run("Audio segment slicing", TestSegmentSlicing);
        Run("Audio segment merging", TestSegmentMerging);
        Run("Audio gain multiplier", TestSegmentGain);
        Run("Editing selection conversion", TestEditRange);
        Run("Timeline replacement", TestTimelineReplacement);
        Run("Undo and redo history", TestEditHistory);
        Run("Redo branch invalidation", TestRedoInvalidation);
        Run("Editing history memory limit", TestHistoryLimit);
        Run("Two-hour editing timeline", TestLargeTimeline);
        Run("Independent session editing", TestIndependentSessionEditing);
        Run("Session editing time conversion", TestSessionEditingTime);
        Run("Session editing saved revision", TestSessionSavedRevision);
        Run("Session editing history retention", TestSessionHistoryRetention);
    }

    private static AudioTimeline CreateTestTimeline()
    {
        return AudioTimeline.FromRecording(Guid.NewGuid(), 480000, 48000, 2);
    }

    private static void TestTimelineCreation()
    {
        var timeline = CreateTestTimeline();

        Check(timeline.TotalFrames == 480000, "Incorrect timeline frame count.");
        Check(timeline.SegmentCount == 1, "Original timeline should contain one segment.");
        Check(timeline.Duration == TimeSpan.FromSeconds(10), "Incorrect timeline duration.");
    }

    private static void TestSegmentSlicing()
    {
        var segment = new AudioSegment(Guid.NewGuid(), 1000, 5000);
        var slice = segment.Slice(1000, 2000);

        Check(slice.StartFrame == 2000, "Incorrect segment start.");
        Check(slice.FrameCount == 2000, "Incorrect segment length.");
        Check(segment.FrameCount == 5000, "Original segment was modified.");
    }

    private static void TestSegmentMerging()
    {
        Guid id = Guid.NewGuid();

        var timeline = new AudioTimeline(48000, 2,
            [
                new AudioSegment(id, 0, 100),
                new AudioSegment(id, 100, 100),
                new AudioSegment(id, 200, 100)
            ]);

        Check(timeline.SegmentCount == 1, "Compatible segments were not merged.");
        Check(timeline.TotalFrames == 300, "Merged frame count is incorrect.");
    }

    private static void TestSegmentGain()
    {
        var segment = new AudioSegment(Guid.NewGuid(), 0, 48000);
        var amplified = segment.ApplyGain(2.0);

        Check(amplified.Gain == 2.0, "Gain application failed.");
        Check(Math.Abs(amplified.GainDb - 6.0206) < 0.001, "Incorrect gain decibel conversion.");
        Check(segment.Gain == 1.0, "Original gain was modified.");
    }

    private static void TestEditRange()
    {
        var range = AudioEditRange.FromTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), 48000, 480000);

        Check(range.StartFrame == 96000, "Incorrect selection start.");
        Check(range.EndFrame == 240000, "Incorrect selection end.");
        Check(range.FrameCount == 144000, "Incorrect selection length.");
    }

    private static void TestTimelineReplacement()
    {
        var timeline = CreateTestTimeline();
        var range = new AudioEditRange(48000, 96000);
        var empty = AudioTimeline.Empty(48000, 2);
        var result = timeline.Replace(range, empty);

        Check(result.TotalFrames == 432000, "Timeline deletion failed.");
        Check(timeline.TotalFrames == 480000, "Original recording timeline was modified.");
        Check(result.SegmentCount == 2, "Expected two remaining audio segments.");
    }

    private static void TestEditHistory()
    {
        var timeline = CreateTestTimeline();
        var original = AudioEditSnapshot.Create(timeline);
        var history = new AudioEditHistory(original);
        var trimmed = timeline.Slice(new AudioEditRange(0, 240000));
        var next = AudioEditSnapshot.Create(trimmed);

        history.Execute("Trim Audio", next);

        Check(history.CanUndo, "Undo should be available.");
        Check(history.HasUnsavedChanges, "Edit should mark the revision as changed.");
        Check(history.Undo(), "Undo failed.");
        Check(history.Current.Timeline.TotalFrames == 480000, "Undo did not restore the original timeline.");
        Check(!history.HasUnsavedChanges, "Undo did not restore the saved revision.");
        Check(history.Redo(), "Redo failed.");
        Check(history.Current.Timeline.TotalFrames == 240000, "Redo did not restore the edited timeline.");

        history.MarkSaved();

        Check(!history.HasUnsavedChanges, "Saved revision tracking failed.");
    }

    private static void TestRedoInvalidation()
    {
        var timeline = CreateTestTimeline();
        var history = new AudioEditHistory(AudioEditSnapshot.Create(timeline));

        history.Execute("First edit", AudioEditSnapshot.Create(timeline));
        history.Undo();

        Check(history.CanRedo, "Redo should be available.");
        history.Execute("Replacement edit", AudioEditSnapshot.Create(timeline));
        Check(!history.CanRedo, "An obsolete redo branch was retained.");
    }

    private static void TestHistoryLimit()
    {
        var timeline = CreateTestTimeline();
        var history = new AudioEditHistory(AudioEditSnapshot.Create(timeline), 10);

        for (int i = 0; i < 100; i++)
        {
            history.Execute($"Edit {i}", AudioEditSnapshot.Create(timeline));
        }

        Check(history.HistoryCount == 10, "History exceeded the configured operation limit.");
        Check(history.UndoCount == 10, "Incorrect available undo count.");
    }

    private static void TestLargeTimeline()
    {
        var timeline = AudioTimeline.FromRecording(Guid.NewGuid(), 345600000L, 48000, 2);

        Check(timeline.Duration == TimeSpan.FromHours(2), "Incorrect two-hour timeline duration.");
        Check(timeline.SegmentCount == 1, "A large unedited recording should use one segment.");

        var range = AudioEditRange.FromTime(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(90), 48000, timeline.TotalFrames);

        var selection = timeline.Slice(range);

        Check(selection.Duration == TimeSpan.FromHours(1), "Incorrect extracted selection duration.");
        Check(selection.SegmentCount == 1, "Unnecessary segments created.");
    }
}