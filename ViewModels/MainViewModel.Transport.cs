using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    // Shared Stop button

    private bool CanTransportStop()
    {
        return IsRecording
            ? CanStop()
            : IsPlaying && !playbackStopRequested;
    }

    [RelayCommand(CanExecute = nameof(CanTransportStop))]
    private void TransportStop()
    {
        if (IsRecording)
        {
            Stop();

            return;
        }

        if (IsPlaying)
            StopPlayback();
    }

    // Shared Pause button

    private bool CanTransportPause()
    {
        return IsRecording
            ? CanPauseRecording()
            : IsPlaying &&
              !playbackStopRequested &&
              !pendingSeekPosition.HasValue;
    }

    [RelayCommand(CanExecute = nameof(CanTransportPause))]
    private void TransportPause()
    {
        if (IsRecording)
        {
            PauseRecording();

            return;
        }

        if (IsPlaying)
            TogglePlaybackPause();
    }

    // Spacebar transport control

    [RelayCommand]
    private void TogglePlayback()
    {
        if (IsRecording)
        {
            Stop();

            return;
        }

        if (IsPlaying)
        {
            if (IsPaused)
                TogglePlaybackPause();
            else
                StopPlayback();

            return;
        }

        PlayAudio();
    }

    // Navigation controls

    private bool CanNavigateAudio()
    {
        return CanSeekAudio();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateAudio))]
    private void SkipToBeginning()
    {
        if (!CanNavigateAudio())
            return;

        SeekToPosition(TimeSpan.Zero);

        if (!IsPlaying)
        {
            SelectionStart = TimeSpan.Zero;
            SelectionEnd = TimeSpan.Zero;

            StatusMessage = "Beginning of recording";
        }
    }

    [RelayCommand(CanExecute = nameof(CanNavigateAudio))]
    private void SkipToEnd()
    {
        if (!CanNavigateAudio())
            return;

        SeekToPosition(Duration);

        if (!IsPlaying)
        {
            SelectionStart = Duration;
            SelectionEnd = Duration;

            StatusMessage = "End of recording";
        }
    }
}