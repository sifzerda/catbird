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

    private bool CanPasteAudio() => CanUseEditHistory() && ActiveEditState is { } state &&
        (HasAudio || !state.HasAudio) && audioClipboard.CanPaste(state);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void CopyAudio() => RunClipboardEdit("Copy");

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void CutAudio() => RunClipboardEdit("Cut");

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void DeleteAudio() => RunClipboardEdit("Delete");

    [RelayCommand(CanExecute = nameof(CanPasteAudio))]
    private void PasteAudio() => RunClipboardEdit("Paste");

    private void RunClipboardEdit(string operation)
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox) return;
        var state = ActiveEditState;
        if (state == null || !(operation == "Paste" ? CanPasteAudio() : CanEditSelection())) return;
        var range = GetEditingSelection();
        long cursor = GetEditingCursorFrame();
        try
        {
            switch (operation)
            {
                case "Copy":
                    audioClipboard.Copy(state, range);
                    StatusMessage = $"Copied {audioClipboard.FrameCount:N0} frames within this recording";
                    return;
                case "Cut":
                case "Delete":
                    audioClipboard.Remove(state, range, cursor, operation == "Cut");
                    break;
                case "Paste":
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
            MessageBox.Show(ex.Message, $"Catbird - {operation}", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { RefreshClipboardCommands(); }
    }

    private void RefreshClipboardCommands()
    {
        CopyAudioCommand.NotifyCanExecuteChanged();
        CutAudioCommand.NotifyCanExecuteChanged();
        PasteAudioCommand.NotifyCanExecuteChanged();
        DeleteAudioCommand.NotifyCanExecuteChanged();
    }
}
