using System.ComponentModel;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Playback;
using CommunityToolkit.Mvvm.Input;
using NAudio.Wave;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private WasapiPlaybackService? playbackService;

    private bool playbackInitialised;

    private bool playbackStopRequested;

    // Initialise playback controls

    private void InitialisePlayback()
    {
        if (playbackInitialised)
            return;

        playbackInitialised = true;

        PropertyChanged += Playback_PropertyChanged;
    }

    // Respond to playback settings and transport changes

    private void Playback_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Volume))
        {
            if (playbackService != null)
                playbackService.Volume = (float)Volume;
        }

        if (e.PropertyName is nameof(IsPlaying)
            or nameof(IsRecording)
            or nameof(IsPaused)
            or nameof(HasAudio)
            or nameof(ActiveSession)
            or nameof(SelectedPlaybackDevice)
            or nameof(IsGeneratingTestAudio)
            or nameof(IsProjectBusy))
        {
            RefreshTransportCommands();
        }
    }

    // Enable and disable transport buttons

    private void RefreshTransportCommands()
    {
        PlayAudioCommand.NotifyCanExecuteChanged();

        TransportStopCommand.NotifyCanExecuteChanged();

        TransportPauseCommand.NotifyCanExecuteChanged();

        SkipToBeginningCommand.NotifyCanExecuteChanged();

        SkipToEndCommand.NotifyCanExecuteChanged();
    }

    // Determine whether playback can begin

    private bool CanPlayAudio()
    {
        if (IsRecording ||
            IsGeneratingTestAudio ||
            IsProjectBusy ||
            playbackStopRequested)
        {
            return false;
        }

        if (IsPlaying)
            return IsPaused;

        return HasAudio &&
               ActiveSession != null &&
               !ActiveSession.IsDemo &&
               !ActiveSession.RequiresRecovery &&
               SelectedPlaybackDevice != null;
    }

    // Start or resume playback

    [RelayCommand(CanExecute = nameof(CanPlayAudio))]
    private void PlayAudio()
    {
        if (!CanPlayAudio())
            return;

        try
        {
            // Resume existing playback

            if (IsPlaying && IsPaused && playbackService != null)
            {
                playbackService.Play();

                IsPaused = false;

                StartPlaybackPositionTimer();

                StatusMessage = "Playing";

                return;
            }

            var session = ActiveSession;

            var device = SelectedPlaybackDevice;

            if (session == null || device == null)
                return;

            if (device.Host != AudioHostType.Wasapi)
            {
                MessageBox.Show(
                    "Select Windows WASAPI for playback.",
                    "Catbird - Playback",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            ReleasePlayback();

            playbackService = new WasapiPlaybackService();

            playbackService.PlaybackStopped +=
                PlaybackService_PlaybackStopped;

            playbackService.Volume = (float)Volume;

            playbackService.Load(session, device);

            // Restart from the beginning if positioned at the end

            if (CurrentPosition >= playbackService.Duration)
                CurrentPosition = TimeSpan.Zero;

            playbackService.Seek(CurrentPosition);

            CapturePlaybackOrigin();

            playbackStopRequested = false;

            IsPlaying = true;

            IsPaused = false;

            playbackService.Play();

            StartPlaybackPositionTimer();

            StatusMessage = $"Playing • {session.Name}";
        }
        catch (Exception ex)
        {
            HandlePlaybackError(ex);
        }
    }

    // Pause or resume playback

    // Pause and resume playback with cursor synchronisation

    private void TogglePlaybackPause()
    {
        if (playbackService == null ||
            !IsPlaying ||
            playbackStopRequested)
        {
            return;
        }

        try
        {
            if (IsPaused)
            {
                playbackService.Play();

                IsPaused = false;

                StartPlaybackPositionTimer();

                StatusMessage = "Playing";
            }
            else
            {
                playbackService.Pause();

                StopPlaybackPositionTimer();

                TimeSpan position = playbackService.PlaybackPosition;

                if (position > CurrentPosition)
                    CurrentPosition = position;

                IsPaused = true;

                StatusMessage = "Playback paused";
            }
        }
        catch (Exception ex)
        {
            HandlePlaybackError(ex);
        }
    }

    // Stop playback

    private void StopPlayback()
    {
        if (playbackService == null ||
            !IsPlaying ||
            playbackStopRequested)
        {
            return;
        }

        try
        {
            playbackStopRequested = true;

            StopPlaybackPositionTimer();

            RefreshTransportCommands();

            StatusMessage = "Stopping playback...";

            playbackService.Stop();
        }
        catch (Exception ex)
        {
            HandlePlaybackError(ex);
        }
    }

    // Playback completed or stopped

    // Handle normal completion, manual stop and device errors

    private void PlaybackService_PlaybackStopped(
        object? sender,
        StoppedEventArgs e)
    {
        if (!ReferenceEquals(sender, playbackService))
            return;

        StopPlaybackPositionTimer();

        bool userStopped = playbackStopRequested;

        ReleasePlayback();

        IsPlaying = false;
        IsPaused = false;

        playbackStopRequested = false;

        if (e.Exception != null)
        {
            StatusMessage = "Playback interrupted";

            MessageBox.Show(
                e.Exception.Message,
                "Catbird - Playback Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        else
        {
            if (userStopped)
            {
                RestorePlaybackOrigin();
            }
            else
            {
                CurrentPosition = Duration;

                FollowPlaybackCursor();
            }

            StatusMessage = "Ready";
        }

        RefreshTransportCommands();
    }

    // Playback error handling

    private void HandlePlaybackError(Exception ex)
    {
        StopPlaybackPositionTimer();

        ReleasePlayback();

        playbackStopRequested = false;

        IsPlaying = false;
        IsPaused = false;

        StatusMessage = "Playback failed";

        RefreshTransportCommands();

        MessageBox.Show(
            ex.Message,
            "Catbird - Playback Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    // Release the audio device and recording file

    private void ReleasePlayback()
    {
        if (playbackService == null)
            return;

        playbackService.PlaybackStopped -=
            PlaybackService_PlaybackStopped;

        playbackService.Dispose();
        playbackService = null;
    }

    // Application shutdown

    public void DisposePlayback()
    {
        PropertyChanged -= Playback_PropertyChanged;

        DisposePlaybackPositionTimer();

        ReleasePlayback();

        playbackInitialised = false;
        playbackStopRequested = false;

        IsPlaying = false;
        IsPaused = false;
    }
}