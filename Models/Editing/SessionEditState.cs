using Catbird.Services.Audio.Editing;

namespace Catbird.Models.Editing;

public sealed class SessionEditState
{
    public Guid SessionId { get; }

    public AudioTimeline OriginalTimeline { get; }

    public AudioEditHistory History { get; }

    public AudioTimeline Timeline => History.Current.Timeline;

    public long OriginalFrameCount => OriginalTimeline.TotalFrames;

    public long FrameCount => Timeline.TotalFrames;

    public TimeSpan Duration => Timeline.Duration;

    public int SampleRate => Timeline.SampleRate;

    public int Channels => Timeline.Channels;

    public bool CanUndo => History.CanUndo;

    public bool CanRedo => History.CanRedo;

    public int UndoCount => History.UndoCount;

    public int RedoCount => History.RedoCount;

    public bool HasUnsavedEdits => History.HasUnsavedChanges;

    public bool HasAudio => !Timeline.IsEmpty;

    public bool IsOriginal =>
        ReferenceEquals(Timeline, OriginalTimeline);

    public SessionEditState(
        Guid sessionId,
        long frameCount,
        int sampleRate,
        int channels)
    {
        if (sessionId == Guid.Empty)
            throw new ArgumentException(
                "A valid recording session ID is required.",
                nameof(sessionId));

        SessionId = sessionId;

        OriginalTimeline = AudioTimeline.FromRecording(
            sessionId,
            frameCount,
            sampleRate,
            channels);

        var initialState = AudioEditSnapshot.Create(
            OriginalTimeline);

        History = new AudioEditHistory(initialState);
    }

    // Apply a new editing operation

    public void ApplyEdit(
        string description,
        AudioTimeline timeline,
        AudioEditRange selection,
        long cursorFrame)
    {
        var snapshot = new AudioEditSnapshot(
            timeline,
            selection,
            cursorFrame);

        History.Execute(description, snapshot);
    }

    // Restore the previous edit

    public bool Undo()
    {
        return History.Undo();
    }

    // Restore the next edit

    public bool Redo()
    {
        return History.Redo();
    }

    // Mark the current editing revision as saved

    public void MarkSaved()
    {
        History.MarkSaved();
    }

    // Remove undo and redo history

    public void ClearHistory()
    {
        History.ClearHistory();
    }

    // Convert a time position into a frame

    public long TimeToFrame(TimeSpan position)
    {
        long frame = checked((long)Math.Round(
            position.TotalSeconds * SampleRate));

        return Math.Clamp(frame, 0, FrameCount);
    }

    // Convert a frame into a time position

    public TimeSpan FrameToTime(long frame)
    {
        frame = Math.Clamp(frame, 0, FrameCount);

        return TimeSpan.FromSeconds(
            (double)frame / SampleRate);
    }

    // Convert the current audio selection into an editing range

    public AudioEditRange CreateSelection(
        TimeSpan start,
        TimeSpan end)
    {
        return AudioEditRange.FromTime(
            start,
            end,
            SampleRate,
            FrameCount);
    }
}