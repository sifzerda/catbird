using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

public sealed class SessionEditManager
{
    private readonly Dictionary<Guid, SessionEditState> states = new();

    public int Count => states.Count;

    // Retrieve or initialise a session's editing state

    public SessionEditState GetOrCreate(RecordingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.IsRecording)
            throw new InvalidOperationException("Stop recording before initialising audio editing.");

        if (session.RequiresRecovery)
            throw new InvalidOperationException("Recover the recording before editing.");

        if (session.IsDemo)
            throw new InvalidOperationException("Demo recordings cannot be edited.");

        if (states.TryGetValue(session.Id, out var existing))
        {
            bool formatChanged = existing.SampleRate != session.SampleRate || existing.Channels != session.Channels;

            bool sourceChanged = existing.OriginalFrameCount != session.FrameCount;

            if (!formatChanged && !sourceChanged)
                return existing;

            // Protect edits if the underlying recording changes

            if (!existing.IsOriginal || existing.CanUndo || existing.CanRedo)
            {
                throw new InvalidOperationException("The original recording changed while editing history exists.");
            }

            states.Remove(session.Id);
        }

        var state = new SessionEditState(session.Id, session.FrameCount, session.SampleRate, session.Channels);

        states.Add(session.Id, state);

        return state;
    }

    // Retrieve an existing editing state

    public SessionEditState? Get(Guid sessionId)
    {
        return states.TryGetValue(sessionId, out var state)
            ? state
            : null;
    }

    // Determine whether a recording has unsaved edits

    public bool HasUnsavedEdits(Guid sessionId)
    {
        return states.TryGetValue(sessionId, out var state) && state.HasUnsavedEdits;
    }

    // Remove editing history after permanently discarding a recording

    public bool Remove(Guid sessionId)
    {
        return states.Remove(sessionId);
    }

    // Collect statistics for diagnostics

    public int TotalUndoOperations => states.Values.Sum(state => state.UndoCount);

    public int TotalRedoOperations => states.Values.Sum(state => state.RedoCount);

    public int TotalSegments => states.Values.Sum(state => state.Timeline.SegmentCount);

    public int ModifiedSessions => states.Values.Count(state => state.HasUnsavedEdits);
}