using Catbird.Models.Editing;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    // Undo and redo descriptions

    public string UndoMenuText =>
        ActiveEditState?.History.UndoDescription is string description
            ? $"Undo {description}"
            : "Undo";

    public string RedoMenuText =>
        ActiveEditState?.History.RedoDescription is string description
            ? $"Redo {description}"
            : "Redo";

    public string UndoToolTip =>
        $"{UndoMenuText} (Ctrl+Z)";

    public string RedoToolTip =>
        $"{RedoMenuText} (Ctrl+Y)";

    // Determine whether editing history can be modified

    private bool CanUseEditHistory()
    {
        return ActiveEditState != null &&
               ActiveSession != null &&
               ActiveEditState.SessionId == ActiveSession.Id &&
               !ActiveSession.RequiresRecovery &&
               !ActiveSession.IsRecording &&
               !IsSessionBusy;
    }

    private bool CanUndoEdit() => CanUseEditHistory() && ActiveEditState?.CanUndo == true;
    private bool CanRedoEdit() => CanUseEditHistory() && ActiveEditState?.CanRedo == true;

    [RelayCommand(CanExecute = nameof(CanUndoEdit))]
    private void UndoEdit() => MoveEditHistory(redo: false);

    [RelayCommand(CanExecute = nameof(CanRedoEdit))]
    private void RedoEdit() => MoveEditHistory(redo: true);

    private void MoveEditHistory(bool redo)
    {
        if (!(redo ? CanRedoEdit() : CanUndoEdit()) || ActiveEditState is not { } state)
            return;

        string description = (redo ? state.History.RedoDescription : state.History.UndoDescription) ?? "Edit";
        bool changed = redo ? state.Redo() : state.Undo();
        if (!changed) return;

        RestoreEditSnapshot(state);
        StatusMessage = redo ? $"Redid {description}" : $"Undid {description}";
    }

    // Restore cursor, selection and timeline information

    private void RestoreEditSnapshot(SessionEditState state)
    {
        var snapshot = state.History.Current;

        Duration = state.Duration;
        HasAudio = state.HasAudio;

        CurrentPosition = state.FrameToTime(
            snapshot.CursorFrame);

        SelectionStart = state.FrameToTime(
            snapshot.Selection.StartFrame);

        SelectionEnd = state.FrameToTime(
            snapshot.Selection.EndFrame);

        RefreshEditingProperties();

        EditingTimelineChanged?.Invoke(this, EventArgs.Empty);
    }

    // Notify the waveform and playback systems of timeline changes

    public event EventHandler? EditingTimelineChanged;

    // Refresh editing history controls

    private void RefreshEditHistoryCommands()
    {
        OnPropertyChanged(nameof(UndoMenuText));
        OnPropertyChanged(nameof(RedoMenuText));

        OnPropertyChanged(nameof(UndoToolTip));
        OnPropertyChanged(nameof(RedoToolTip));

        RefreshClipboardCommands();
        AmplifyCommand.NotifyCanExecuteChanged();
        NormaliseCommand.NotifyCanExecuteChanged();
        UndoEditCommand.NotifyCanExecuteChanged();
        RedoEditCommand.NotifyCanExecuteChanged();
    }
}
