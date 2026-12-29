using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Catbird.Services.Audio.Editing;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly TimelineClipboard audioClipboard = new();

    private bool CanEditSelection() => CanUseEditHistory() && HasAudio &&
        ActiveEditState?.HasAudio == true && HasSelection && !GetEditingSelection().IsEmpty;

    private bool CanTrimAudio() => CanEditSelection() && ActiveEditState is { } state &&
        GetEditingSelection().FrameCount < state.FrameCount;

    [RelayCommand(CanExecute = nameof(CanTrimAudio))]
    private void TrimAudio() => RunClipboardEdit(ClipboardOperation.Trim);

    private bool CanPasteAudio() => audioClipboard.HasContent && !IsSessionBusy &&
        ActiveSession is { } target && (ActiveEditState is { } state
            ? CanUseEditHistory() && (HasAudio || !state.HasAudio)
            : TimelineClipboard.IsBlank(target));

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void CopyAudio() => RunClipboardEdit(ClipboardOperation.Copy);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void CutAudio() => RunClipboardEdit(ClipboardOperation.Cut);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void DeleteAudio() => RunClipboardEdit(ClipboardOperation.Delete);

    [RelayCommand(CanExecute = nameof(CanPasteAudio))]
    private async Task PasteAudioAsync()
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox || !CanPasteAudio()) return;
        var state = ActiveEditState;
        var destination = ActiveSession;
        if (destination == null) return;
        if (state != null && audioClipboard.CanPaste(state)) { RunClipboardEdit(ClipboardOperation.Paste); return; }
        var source = Sessions.Concat(ClosedSessions).FirstOrDefault(s => s.Id == audioClipboard.SourceSessionId);
        if (source == null) { StatusMessage = "Copy audio again before pasting."; return; }
        var range = GetEditingSelection();
        long cursor = GetEditingCursorFrame();
        try
        {
            IsProjectBusy = true;
            StatusMessage = "Copying audio to this recording...";
            if (state == null)
            {
                try { await audioClipboard.PasteIntoBlankAsync(source, destination); }
                finally
                {
                    if (destination.FrameCount > 0)
                    {
                        sessionStorage.SaveMetadata(destination);
                        if (ActiveSession == destination)
                        {
                            InitialiseSessionEditing();
                            RestoreWorkspaceState();
                            AudioChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                }
                return;
            }
            await audioClipboard.PasteFromAsync(source, destination, state, range, cursor);
            if (ActiveSession == destination && ActiveEditState == state)
            {
                RestoreEditSnapshot(state);
                SaveWorkspaceState();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = "Paste failed";
            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, "Catbird - Paste", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsProjectBusy = false;
            RefreshClipboardCommands();
        }
    }

    private enum ClipboardOperation { Trim, Copy, Cut, Delete, Paste }

    private void RunClipboardEdit(ClipboardOperation operation)
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox) return;
        var state = ActiveEditState;
        if (state == null || !(operation == ClipboardOperation.Paste ? CanPasteAudio() : CanEditSelection())) return;
        var range = GetEditingSelection();
        long cursor = GetEditingCursorFrame();
        try
        {
            switch (operation)
            {
                case ClipboardOperation.Trim:
                    if (!TimelineClipboard.TrimToSelection(state, range, cursor)) return;
                    FitToWindow();
                    break;
                case ClipboardOperation.Copy:
                    audioClipboard.Copy(state, range);
                    StatusMessage = $"Copied {audioClipboard.FrameCount:N0} frames to the Catbird clipboard";
                    return;
                case ClipboardOperation.Cut:
                case ClipboardOperation.Delete:
                    audioClipboard.Remove(state, range, cursor, operation == ClipboardOperation.Cut);
                    break;
                case ClipboardOperation.Paste:
                    audioClipboard.Paste(state, range, cursor);
                    break;
                default:
                    return;
            }
            RestoreEditSnapshot(state);
            SaveWorkspaceState();
        }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, $"Catbird - {operation}", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { RefreshClipboardCommands(); }
    }

    private void RefreshClipboardCommands()
    {
        ExportAudioCommand.NotifyCanExecuteChanged();
        ExportSelectionCommand.NotifyCanExecuteChanged();
        TrimAudioCommand.NotifyCanExecuteChanged();
        CopyAudioCommand.NotifyCanExecuteChanged();
        CutAudioCommand.NotifyCanExecuteChanged();
        PasteAudioCommand.NotifyCanExecuteChanged();
        DeleteAudioCommand.NotifyCanExecuteChanged();
    }
}
