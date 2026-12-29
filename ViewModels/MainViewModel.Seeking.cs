using Catbird.Models.Audio;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private TimeSpan? pendingSeekPosition;

    private bool resumeAfterSeek;

    private bool seekPaused;

    // Determine whether waveform navigation is available

    private bool CanSeekAudio()
    {
        return HasAudio &&
               !IsRecording &&
               !IsGeneratingTestAudio &&
               !IsProjectBusy &&
               !playbackStopRequested;
    }

    // Seek to an absolute position

    public void SeekToPosition(TimeSpan position)
    {
        if (!CanSeekAudio())
            return;

        position = ClampPlaybackPosition(position);

        CurrentPosition = position;

        FollowPlaybackCursor();

        // Position the cursor while stopped

        if (!IsPlaying || playbackService == null)
            return;

        // Replace any pending seek with the latest request

        if (pendingSeekPosition.HasValue)
        {
            pendingSeekPosition = position;

            return;
        }

        // A previous seek has already stopped the device
        // while preserving the paused interface state

        if (seekPaused)
        {
            try
            {
                if (position >= playbackService.RangeEnd)
                {
                    pendingSeekPosition = position;

                    resumeAfterSeek = false;

                    CompletePlaybackSeek();

                    return;
                }

                playbackService.Seek(position);

                StatusMessage = "Playback paused";
            }
            catch (Exception ex)
            {
                HandlePlaybackError(ex);
            }

            return;
        }

        pendingSeekPosition = position;

        resumeAfterSeek = !IsPaused;

        StopPlaybackPositionTimer();

        StatusMessage = "Seeking...";

        try
        {
            playbackService.Stop();
        }
        catch (Exception ex)
        {
            ClearSeekingState();

            HandlePlaybackError(ex);
        }
    }

    // Complete the seek after the playback device has stopped

    private void CompletePlaybackSeek()
    {
        if (playbackService == null || pendingSeekPosition == null)
            return;

        TimeSpan target = pendingSeekPosition.Value;

        bool resume = resumeAfterSeek;

        pendingSeekPosition = null;

        resumeAfterSeek = false;

        try
        {
            CurrentPosition = target;

            // Reaching the end completes playback

            TimeSpan endPosition = IsSelectionPlayback
                ? playbackRangeEnd
                : Duration;

            if (target >= endPosition)
            {
                bool playedSelection = IsSelectionPlayback;

                ReleasePlayback();

                ClearSelectionPlayback();

                IsPlaying = false;

                IsPaused = false;

                seekPaused = false;

                CurrentPosition = endPosition;

                StatusMessage = playedSelection
                    ? "End of selection"
                    : "End of recording";

                RefreshTransportCommands();

                return;
            }

            playbackService.Seek(target);

            if (resume)
            {
                seekPaused = false;

                playbackService.Play();

                IsPaused = false;

                StartPlaybackPositionTimer();

                StatusMessage = "Playing";
            }
            else
            {
                seekPaused = true;

                IsPaused = true;

                StatusMessage = "Playback paused";
            }

            FollowPlaybackCursor();

            RefreshTransportCommands();
        }
        catch (Exception ex)
        {
            ClearSeekingState();

            HandlePlaybackError(ex);
        }
    }

    // Keep playback positions inside the active playback range

    private TimeSpan ClampPlaybackPosition(TimeSpan position)
    {
        TimeSpan minimum = IsSelectionPlayback
            ? playbackRangeStart
            : TimeSpan.Zero;

        TimeSpan maximum = IsSelectionPlayback
            ? playbackRangeEnd
            : Duration;

        if (position < minimum)
            return minimum;

        if (position > maximum)
            return maximum;

        return position;
    }

    // Relative navigation

    private void SeekRelative(double seconds)
    {
        if (!CanSeekAudio())
            return;

        SeekToPosition(
            CurrentPosition + TimeSpan.FromSeconds(seconds));
    }

    [RelayCommand]
    private void SeekBackward()
    {
        SeekRelative(-5);
    }

    [RelayCommand]
    private void SeekForward()
    {
        SeekRelative(5);
    }

    [RelayCommand]
    private void SeekBackwardLarge()
    {
        SeekRelative(-30);
    }

    [RelayCommand]
    private void SeekForwardLarge()
    {
        SeekRelative(30);
    }

    // Clear incomplete seek requests

    private void ClearSeekingState()
    {
        pendingSeekPosition = null;

        resumeAfterSeek = false;

        seekPaused = false;
    }
}