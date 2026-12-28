using System.Windows.Threading;
using Catbird.Models.Audio;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private DispatcherTimer? playbackPositionTimer;

    private TimeSpan playbackOrigin;

    private const int PlaybackRefreshMilliseconds = 33;

    // Start synchronising the waveform and timestamp

    private void StartPlaybackPositionTimer()
    {
        if (playbackPositionTimer == null)
        {
            playbackPositionTimer = new DispatcherTimer(
                DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(
                    PlaybackRefreshMilliseconds)
            };

            playbackPositionTimer.Tick += PlaybackPositionTimer_Tick;
        }

        ResetRecordingMeters();
        playbackPositionTimer.Start();
    }

    // Stop cursor updates

    private void StopPlaybackPositionTimer()
    {
        playbackPositionTimer?.Stop();
        playbackService?.OutputMeter?.Reset();
        if (!IsRecording) ResetRecordingMeters();
    }

    // Update the current audible position

    private void PlaybackPositionTimer_Tick(
        object? sender, EventArgs e)
    {
        if (playbackService == null ||
            !IsPlaying ||
            IsPaused ||
            playbackStopRequested)
        {
            return;
        }

        if (playbackService.State != AudioPlaybackState.Playing)
            return;

        try
        {
            if (playbackService.OutputMeter is { } meter)
                UpdateRecordingMeters(meter);

            TimeSpan position = playbackService.PlaybackPosition;

            if (position > Duration)
                position = Duration;

            // Permit backwards movement when crossing loop boundaries

            if (position < CurrentPosition && !IsLoopEnabled && playbackService.CompletedLoops == 0)
            {
                return;
            }

            CurrentPosition = position;

            FollowPlaybackCursor();
        }
        catch (Exception ex)
        {
            StopPlaybackPositionTimer();

            HandlePlaybackError(ex);
        }
    }

    // Scroll the timeline when the cursor approaches the edge

    private void FollowPlaybackCursor()
    {
        if (ZoomLevel <= 1 || Duration <= TimeSpan.Zero)
            return;

        double totalSeconds = Duration.TotalSeconds;

        double visibleSeconds = totalSeconds / ZoomLevel;

        if (visibleSeconds <= 0)
            return;

        double position = CurrentPosition.TotalSeconds;

        double visibleStart = ScrollPosition;

        double threshold = visibleStart + visibleSeconds * 0.90;

        if (position >= threshold || position < visibleStart)
        {
            double maximumScroll = Math.Max(
                0, totalSeconds - visibleSeconds);

            double target = Math.Clamp(
                position - visibleSeconds * 0.15,
                0,
                maximumScroll);

            if (Math.Abs(target - ScrollPosition) > 0.0001)
                ScrollPosition = target;
        }
    }

    // Preserve the playback starting position

    private void CapturePlaybackOrigin()
    {
        playbackOrigin = CurrentPosition;
    }

    // Return to playback starting position

    private void RestorePlaybackOrigin()
    {
        CurrentPosition = playbackOrigin;

        FollowPlaybackCursor();
    }

    // Release the playback position timer

    private void DisposePlaybackPositionTimer()
    {
        if (playbackPositionTimer == null)
            return;

        playbackPositionTimer.Stop();

        playbackPositionTimer.Tick -= PlaybackPositionTimer_Tick;

        playbackPositionTimer = null;
    }
}