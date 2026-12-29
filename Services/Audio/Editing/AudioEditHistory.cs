using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

public sealed class AudioEditHistory
{
    public const int DefaultMaximumHistory = 100;

    private readonly List<AudioEditHistoryEntry> entries = new();

    private readonly int maximumHistory;

    private int position;

    private Guid savedRevision;

    public AudioEditSnapshot Current { get; private set; }

    public bool CanUndo => position > 0;

    public bool CanRedo => position < entries.Count;

    public int UndoCount => position;

    public int RedoCount => entries.Count - position;

    public int HistoryCount => entries.Count;

    public bool HasUnsavedChanges =>
        Current.RevisionId != savedRevision;

    public string? UndoDescription =>
        CanUndo ? entries[position - 1].Description : null;

    public string? RedoDescription =>
        CanRedo ? entries[position].Description : null;

    public event EventHandler? Changed;

    public AudioEditHistory(
        AudioEditSnapshot initialState,
        int maximumHistory = DefaultMaximumHistory)
    {
        ArgumentNullException.ThrowIfNull(initialState);

        if (maximumHistory <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(maximumHistory));

        this.maximumHistory = maximumHistory;

        Current = initialState;

        savedRevision = initialState.RevisionId;
    }

    // Snapshot the actual pre-edit selection without changing the saved audio revision.
    internal void CaptureView(Catbird.Models.Editing.AudioEditRange selection, long cursor)
    {
        Current = Current.WithView(selection, cursor);
        if (CanUndo) entries[position - 1] = entries[position - 1] with { After = Current };
        if (CanRedo) entries[position] = entries[position] with { Before = Current };
    }

    // Add an editing operation

    public void Execute(
        string description,
        AudioEditSnapshot nextState)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        ArgumentNullException.ThrowIfNull(nextState);

        if (ReferenceEquals(Current, nextState))
            return;

        if (Current.Timeline.SampleRate != nextState.Timeline.SampleRate ||
            Current.Timeline.Channels != nextState.Timeline.Channels)
        {
            throw new InvalidOperationException(
                "An edit cannot change the timeline format.");
        }

        // A new edit invalidates the previous redo branch

        if (CanRedo)
        {
            entries.RemoveRange(
                position, entries.Count - position);
        }

        entries.Add(new AudioEditHistoryEntry(
            description,
            Current,
            nextState,
            DateTimeOffset.UtcNow));

        Current = nextState;

        position++;

        // Prevent unlimited history growth

        if (entries.Count > maximumHistory)
        {
            entries.RemoveAt(0);

            position--;
        }

        NotifyChanged();
    }

    // Undo the previous edit

    public bool Undo()
    {
        if (!CanUndo)
            return false;

        position--;

        Current = entries[position].Before;

        NotifyChanged();

        return true;
    }

    // Restore an undone edit

    public bool Redo()
    {
        if (!CanRedo)
            return false;

        Current = entries[position].After;

        position++;

        NotifyChanged();

        return true;
    }

    // Mark the current editing revision as saved

    public void MarkSaved()
    {
        savedRevision = Current.RevisionId;

        NotifyChanged();
    }

    // Clear history while retaining the current audio

    public void ClearHistory()
    {
        entries.Clear();

        position = 0;

        NotifyChanged();
    }

    // Retrieve history for a future history panel

    public IReadOnlyList<AudioEditHistoryEntry> GetEntries()
    {
        return entries.AsReadOnly();
    }

    internal bool IsSaved(AudioEditSnapshot snapshot) => snapshot.RevisionId == savedRevision;

    internal void Restore(List<AudioEditHistoryEntry> restored, AudioEditSnapshot current,
        int index, Guid saved)
    {
        entries.Clear();
        entries.AddRange(restored);
        Current = current;
        position = index;
        savedRevision = saved;
    }

    private void NotifyChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
