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
        PlayEntireRecordingCommand.NotifyCanExecuteChanged();
        TransportStopCommand.NotifyCanExecuteChanged();

        TransportPauseCommand.NotifyCanExecuteChanged();

        SkipToBeginningCommand.NotifyCanExecuteChanged();

        SkipToEndCommand.NotifyCanExecuteChanged();

        ToggleLoopCommand.NotifyCanExecuteChanged();
    }

    // Determine whether playback can begin

    private bool CanPlayAudio()
    {
        if (IsRecording ||
            IsGeneratingTestAudio ||
            IsProjectBusy ||
            playbackStopRequested ||
            pendingSeekPosition.HasValue)
        {
            return false;
        }

        if (IsPlaying)
            return IsPaused;

        return HasAudio &&
               ActiveSession != null &&
               !ActiveSession.IsDemo &&
               !ActiveSession.RequiresRecovery &&
               ActiveEditState?.HasAudio != false &&
               SelectedPlaybackDevice is { } output && MmePcmProvider.Supports(output);
    }

    // Play the selection or continue from the cursor

    [RelayCommand(CanExecute = nameof(CanPlayAudio))]
    private void PlayAudio()
    {
        StartAudioPlayback(false);
    }

    // Shared playback initialisation

    private void StartAudioPlayback(bool playEntireRecording)
    {
        if (!CanPlayAudio())
            return;

        try
        {
            // Resume paused playback

            if (IsPlaying && IsPaused && playbackService != null)
            {
                seekPaused = false;

                playbackService.Play();

                IsPaused = false;

                StartPlaybackPositionTimer();

                StatusMessage = IsSelectionPlayback
                    ? "Playing selection"
                    : "Playing";

                return;
            }

            var session = ActiveSession;

            var device = SelectedPlaybackDevice;

            if (session == null || device == null)
                return;

            if (!MmePcmProvider.Supports(device))
            {
                global::Catbird.Views.CatbirdDialog.ShowMessage(
                    "Select a WASAPI or MME output for playback.",
                    "Catbird - Playback",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            ReleasePlayback();

            ClearSeekingState();

            ClearSelectionPlayback();

            playbackService = new WasapiPlaybackService();

            playbackService.PlaybackStopped +=
                PlaybackService_PlaybackStopped;

            playbackService.Volume = (float)Volume;
            playbackService.LoopEnabled = IsLoopEnabled;
            var timeline = ActiveEditState?.SessionId == session.Id
    ? ActiveEditState.Timeline
    : null;

            playbackService.Load(session, device, timeline);

            // Configure selection or complete recording playback

            ConfigurePlaybackRange(playEntireRecording);

            CapturePlaybackOrigin();

            playbackStopRequested = false;

            IsPlaying = true;

            IsPaused = false;

            playbackService.Play();

            StartPlaybackPositionTimer();

            FollowPlaybackCursor();

            StatusMessage = (IsLoopEnabled, IsSelectionPlayback) switch
            {
                (true, true) => $"Looping selection • {session.Name}",
                (true, false) => $"Looping recording • {session.Name}",
                (false, true) => $"Playing selection • {session.Name}",
                _ => $"Playing • {session.Name}"
            };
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
            playbackStopRequested ||
            pendingSeekPosition.HasValue)
        {
            return;
        }

        try
        {
            if (IsPaused)
            {
                seekPaused = false;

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

    // Stop playback and cancel pending navigation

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

            bool waitingForSeek = pendingSeekPosition.HasValue;

            bool alreadyStopped = seekPaused;

            ClearSeekingState();

            StopPlaybackPositionTimer();

            RefreshTransportCommands();

            StatusMessage = "Stopping playback...";

            // Device already stopped during a paused seek

            if (alreadyStopped)
            {
                ReleasePlayback();

                ClearSelectionPlayback();

                IsPlaying = false;

                IsPaused = false;

                playbackStopRequested = false;

                RestorePlaybackOrigin();

                StatusMessage = "Ready";

                RefreshTransportCommands();

                return;
            }

            // An existing seek has already requested a device stop

            if (!waitingForSeek)
                playbackService.Stop();
        }
        catch (Exception ex)
        {
            HandlePlaybackError(ex);
        }
    }

    // Playback completed or stopped

    // Handle normal completion, manual stop and device errors

    // Handle playback completion, manual stop and seeking

    private void PlaybackService_PlaybackStopped(
        object? sender, StoppedEventArgs e)
    {
        if (!ReferenceEquals(sender, playbackService))
            return;

        StopPlaybackPositionTimer();

        // Reposition an active playback operation

        if (pendingSeekPosition.HasValue &&
            !playbackStopRequested &&
            e.Exception == null)
        {
            CompletePlaybackSeek();

            return;
        }

        ClearSeekingState();

        bool userStopped = playbackStopRequested;

        bool playedSelection = IsSelectionPlayback;

        TimeSpan completedPosition = playbackRangeEnd;

        ReleasePlayback();

        ClearSelectionPlayback();

        IsPlaying = false;

        IsPaused = false;

        playbackStopRequested = false;

        if (e.Exception != null)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.Playback, e.Exception);
            StatusMessage = "Playback interrupted";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                e.Exception.Message,
                "Catbird - Playback Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        else if (userStopped)
        {
            RestorePlaybackOrigin();

            StatusMessage = "Ready";
        }
        else
        {
            CurrentPosition = playedSelection
                ? completedPosition
                : Duration;

            FollowPlaybackCursor();

            StatusMessage = playedSelection
                ? "Selection playback complete"
                : "Ready";
        }

        RefreshTransportCommands();
    }

    // Playback error handling

    private void HandlePlaybackError(Exception ex)
    {
        global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.Playback, ex);
        ClearSeekingState();
        ClearSelectionPlayback();
        StopPlaybackPositionTimer();

        ReleasePlayback();

        playbackStopRequested = false;

        IsPlaying = false;
        IsPaused = false;

        StatusMessage = "Playback failed";

        RefreshTransportCommands();

        global::Catbird.Views.CatbirdDialog.ShowMessage(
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

        playbackService.PlaybackStopped -= PlaybackService_PlaybackStopped;

        playbackService.Dispose();
        playbackService = null;
    }

    // Application shutdown

    public void DisposePlayback()
    {
        PropertyChanged -= Playback_PropertyChanged;

        DisposePlaybackPositionTimer();
        ClearSeekingState();
        ReleasePlayback();

        playbackInitialised = false;
        playbackStopRequested = false;

        IsPlaying = false;
        IsPaused = false;
    }
}