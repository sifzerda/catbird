using System.Diagnostics;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly SessionEditManager editManager = new();

    [ObservableProperty]
    private SessionEditState? activeEditState;

    // Current editing timeline

    public AudioTimeline? ActiveTimeline => ActiveEditState?.Timeline;

    // Editing information

    public long EditedFrameCount => ActiveEditState?.FrameCount ?? 0;

    public TimeSpan EditedDuration => ActiveEditState?.Duration ?? TimeSpan.Zero;

    public int EditSegmentCount => ActiveTimeline?.SegmentCount ?? 0;

    public int UndoOperationCount => ActiveEditState?.UndoCount ?? 0;

    public int RedoOperationCount => ActiveEditState?.RedoCount ?? 0;

    public bool HasUnsavedEdits => ActiveEditState?.HasUnsavedEdits ?? false;

    public bool CanEditAudio =>
        ActiveEditState != null &&
        ActiveEditState.HasAudio &&
        ActiveSession != null &&
        !ActiveSession.IsRecording &&
        !ActiveSession.RequiresRecovery &&
        !IsSessionBusy;

    // Initialise editing for the current recording

    private void InitialiseSessionEditing()
    {
        var session = ActiveSession;

        if (session == null ||
            session.IsDemo ||
            session.IsRecording ||
            session.RequiresRecovery ||
            session.FrameCount <= 0)
        {
            DetachSessionEditing();

            return;
        }

        try
        {
            var state = editManager.GetOrCreate(session);

            if (ReferenceEquals(ActiveEditState, state))
            {
                RefreshEditingProperties();

                return;
            }

            DetachSessionEditing();

            ActiveEditState = state;

            state.History.Changed += EditHistory_Changed;

            RefreshEditingProperties();
        }
        catch (Exception ex)
        {
            DetachSessionEditing();

            StatusMessage = $"Unable to initialise editing: {ex.Message}";

            Debug.WriteLine(ex);
            editManager.Warning?.Invoke(StatusMessage);
        }
    }

    // Disconnect the previous session without deleting its history

    private void DetachSessionEditing()
    {
        if (ActiveEditState != null)
        {
            ActiveEditState.History.Changed -= EditHistory_Changed;
        }

        ActiveEditState = null;

        RefreshEditingProperties();
    }

    // Notify the interface when editing history changes

    private void EditHistory_Changed(object? sender, EventArgs e)
    {
        if (ActiveEditState == null || !ReferenceEquals(sender, ActiveEditState.History))
        {
            return;
        }

        RefreshEditingProperties();
    }

    // Refresh calculated editing properties

    private void RefreshEditingProperties()
    {
        OnPropertyChanged(nameof(ActiveTimeline));

        OnPropertyChanged(nameof(EditedFrameCount));

        OnPropertyChanged(nameof(EditedDuration));

        OnPropertyChanged(nameof(EditSegmentCount));

        OnPropertyChanged(nameof(UndoOperationCount));

        OnPropertyChanged(nameof(RedoOperationCount));

        OnPropertyChanged(nameof(HasUnsavedEdits));

        OnPropertyChanged(nameof(CanEditAudio));

        RefreshEditHistoryCommands();

        RefreshTransportCommands();
    }

    // Convert the current highlighted selection to frames

    private AudioEditRange GetEditingSelection()
    {
        if (ActiveEditState == null)
            return new AudioEditRange(0, 0);

        return ActiveEditState.CreateSelection(SelectionStart, SelectionEnd);
    }

    // Retrieve the current cursor frame

    private long GetEditingCursorFrame()
    {
        return ActiveEditState?.TimeToFrame(CurrentPosition) ?? 0;
    }
}
