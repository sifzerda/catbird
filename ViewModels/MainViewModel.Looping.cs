using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoopToolTip))]
    private bool isLoopEnabled;

    public string LoopToolTip => IsLoopEnabled
        ? "Disable Loop Playback (L)"
        : "Enable Loop Playback (L)";

    // Update the active playback engine immediately

    partial void OnIsLoopEnabledChanged(bool value)
    {
        if (playbackService != null)
            playbackService.LoopEnabled = value;

        if (IsPlaying && !IsPaused)
        {
            StatusMessage = value
                ? IsSelectionPlayback
                    ? "Looping selection"
                    : "Looping recording"
                : IsSelectionPlayback
                    ? "Playing selection"
                    : "Playing";
        }
        else if (!IsRecording && !IsPlaying)
        {
            StatusMessage = value
                ? "Loop playback enabled"
                : "Loop playback disabled";
        }
    }

    // Toggle loop playback

    private bool CanToggleLoop()
    {
        return !IsRecording &&
               !IsGeneratingTestAudio &&
               !IsProjectBusy;
    }

    [RelayCommand(CanExecute = nameof(CanToggleLoop))]
    private void ToggleLoop()
    {
        IsLoopEnabled = !IsLoopEnabled;
    }
}