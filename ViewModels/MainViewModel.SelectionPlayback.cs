using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private TimeSpan playbackRangeStart;

    private TimeSpan playbackRangeEnd;

    [ObservableProperty]
    private bool isSelectionPlayback;

    // Determine whether a valid audio selection exists

    private bool HasPlayableSelection()
    {
        if (!HasAudio || SampleRate <= 0)
            return false;

        double seconds =
            (SelectionEnd - SelectionStart).TotalSeconds;

        return seconds > 0 &&
               Math.Round(seconds * SampleRate) >= 1;
    }

    // Configure playback for the current selection or recording

    private void ConfigurePlaybackRange(bool playEntireRecording)
    {
        if (playbackService == null)
            return;

        IsSelectionPlayback =
            !playEntireRecording && HasPlayableSelection();

        if (IsSelectionPlayback)
        {
            playbackService.SetPlaybackRange(
                SelectionStart, SelectionEnd);

            playbackRangeStart = playbackService.RangeStart;

            playbackRangeEnd = playbackService.RangeEnd;

            CurrentPosition = playbackRangeStart;
        }
        else
        {
            playbackService.ClearPlaybackRange();

            playbackRangeStart = TimeSpan.Zero;

            playbackRangeEnd = playbackService.Duration;

            if (playEntireRecording ||
                CurrentPosition >= playbackRangeEnd)
            {
                CurrentPosition = TimeSpan.Zero;
            }
        }

        playbackService.Seek(CurrentPosition);
    }

    // Play the entire recording without clearing the selection

    private bool CanPlayEntireRecording()
    {
        return CanPlayAudio() && !IsPlaying;
    }

    [RelayCommand(CanExecute = nameof(CanPlayEntireRecording))]
    private void PlayEntireRecording()
    {
        if (!CanPlayEntireRecording())
            return;

        StartAudioPlayback(true);
    }

    // Reset playback boundaries

    private void ClearSelectionPlayback()
    {
        IsSelectionPlayback = false;

        playbackRangeStart = TimeSpan.Zero;

        playbackRangeEnd = TimeSpan.Zero;
    }
}