using System.IO;
using System.Windows;
using System.Windows.Threading;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Recording;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private CancellationTokenSource? recordingCancellation;

    private AudioDeviceInfo? activeRecordingDevice;
    private RecordingStopState? recordingStopState;

    // Start recording

    [RelayCommand]
    private async Task RecordAsync()
    {
        if (IsSessionBusy)
            return;

        var device = SelectedRecordingDevice;
        var format = SelectedRecordingFormat;

        if (device == null || format == null)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage("Select a recording device and audio format first.", "Catbird - Recording", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        if (!RecordingServiceFactory.IsSupported(device.Host))
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage("The selected audio host does not support recording.", "Catbird - Recording", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        if (format.Channels is not (1 or 2))
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage("Select a mono or stereo recording format.", "Catbird - Recording", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        RecordingSession? session = null;

        var recorder = RecordingServiceFactory.Create(device, format);
        using var cancellation = new CancellationTokenSource();
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };

        int storageCheckCounter = 0;
        int checkpointCheckCounter = 0;
        var stopState = new RecordingStopState();
        var click = metronome is { FollowRecord: true } ? metronome : null;

        try
        {
            IsRecording = true;

            ResetRecordingCheckpoints();

            recordingCancellation = cancellation;

            activeRecordingDevice = device;
            recordingStopState = stopState;

            recorder.PauseController.Reset();

            IsPaused = false;

            StopCommand.NotifyCanExecuteChanged();
            PauseRecordingCommand.NotifyCanExecuteChanged();
            RefreshTransportCommands();

            if (click != null)
            {
                try
                {
                    await click.StartLinkedAsync(cancellation.Token, text => StatusMessage = text);
                    cancellation.Token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    StatusMessage = "Count-in cancelled";
                    return;
                }
                catch (Exception ex)
                {
                    click.EndLinked();
                    StatusMessage = "Recording did not start";
                    global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, "Catbird - Metronome", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            activeRecorder = recorder;
            PauseRecordingCommand.NotifyCanExecuteChanged();
            RefreshTransportCommands();
            SaveWorkspaceState();

            // Create an independent recording session

            var recordingName = NextRecordingName();
            session = sessionManager.CreateSession();
            session.Name = recordingName;

            session.SampleRate = format.SampleRate;
            session.Channels = format.Channels;
            session.BitsPerSample = 32;

            ApplicationTitle = $"{session.Name} - Catbird";

            // Verify available storage

            TimeSpan remainingTime = audioStorageService.GetRemainingRecordingTime(session);

            if (remainingTime < TimeSpan.FromSeconds(30))
                throw new IOException("Insufficient recording storage.");

            // Initialise recording metadata

            session.IsRecording = true;
            ResetRecordingMeters();
            session.HasUnsavedChanges = true;

            sessionStorage.SaveMetadata(session);

            SampleRate = session.SampleRate;
            Channels = session.Channels;

            CurrentPosition = TimeSpan.Zero;
            Duration = TimeSpan.Zero;

            SelectionStart = TimeSpan.Zero;
            SelectionEnd = TimeSpan.Zero;

            HasAudio = false;

            string channelMode = session.Channels == 1 ? "Mono" : "Stereo";

            StatusMessage = $"Recording • {device.Name} • {session.SampleRate:N0} Hz • {channelMode}";

            // Update the recording clock

            timer.Tick += (_, _) =>
            {
                if (!IsPaused)
                {
                    UpdateRecordingMeters(recorder.LevelMeter);

                    long frames = recorder.FramesRecorded;

                    CurrentPosition = TimeSpan.FromSeconds((double)frames / session.SampleRate);

                    Duration = CurrentPosition;
                }

                // Check for newly flushed audio approximately once per second

                if (++checkpointCheckCounter >= 25)
                {
                    checkpointCheckCounter = 0;

                    if (!cancellation.IsCancellationRequested)
                        SaveRecordingCheckpoint(session);
                }

                // Check available storage every five seconds

                if (++storageCheckCounter < 125)
                    return;

                storageCheckCounter = 0;

                try
                {
                    TimeSpan available = audioStorageService.GetRemainingRecordingTime(session);

                    if (available <= TimeSpan.FromSeconds(15))
                    {
                        RequestRecordingStop(RecordingStopReason.InsufficientStorage, "Recording stopped due to low disk space.");
                    }
                }
                catch (Exception ex)
                {
                    RequestRecordingStop(RecordingStopReason.StorageError, $"Storage check failed. {ex.Message}");
                }
            };

            timer.Start();

            // Capture and write audio away from the UI thread

            await Task.Run(async () =>
            {
                using var writer = audioStorageService.CreateWriter(session);

                RegisterRecordingDiagnostics(session, writer.Diagnostics);
                RegisterCheckpointWriter(writer);

                await recorder.RecordAsync(device, session, writer, cancellation.Token);
            });

            click?.EndLinked();
            timer.Stop();

            // The recording queue has finished writing pending audio

            if (stopState.IsDeviceInterruption)
            {
                throw new RecordingDeviceException(stopState.Message);
            }

            // Finalise the recording

            StatusMessage = "Finalising recording...";

            session.FrameCount = audioStorageService.GetFrameCount(session);

            if (audioStorageService.GetIncompleteBytes(session) != 0)
                throw new InvalidDataException("Incomplete audio data detected.");

            session.IsRecording = false;
            session.HasUnsavedChanges = session.FrameCount > 0;

            sessionStorage.SaveMetadata(session);

            Duration = session.Duration;
            CurrentPosition = TimeSpan.Zero;

            HasAudio = session.FrameCount > 0;

            IsRecording = false;

            // Generate the waveform

            if (HasAudio)
            {
                RememberRecording(session);
                StatusMessage = "Recording complete";
                AudioChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                StatusMessage = "No audio received";
            }

            if (stopState.Reason is RecordingStopReason.InsufficientStorage
                or RecordingStopReason.StorageError)
            {
                global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.RecordingStorage);
                global::Catbird.Views.CatbirdDialog.ShowMessage(stopState.Message, "Catbird - Recording", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        catch (RecordingDeviceException ex) when (session != null)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.RecordingDevice, ex);
            click?.EndLinked();
            timer.Stop();

            recordingCancellation = null;

            StopCommand.NotifyCanExecuteChanged();
            PauseRecordingCommand.NotifyCanExecuteChanged();
            RefreshTransportCommands();
            HandleRecordingInterruption(session, ex);
        }

        catch (Exception ex)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.Recording, ex);
            click?.EndLinked();
            timer.Stop();

            if (session != null &&
                (session.IsRecording || session.FrameCount > 0))
            {
                session.IsRecording = false;
                session.RequiresRecovery = true;
                session.RecoveryMessage = ex.Message;
                session.HasUnsavedChanges = true;
            }

            StatusMessage = "Recording interrupted";

            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, "Catbird - Recording Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            click?.EndLinked();
            timer.Stop();

            UpdateRecordingMeters(recorder.LevelMeter);
            StopRecordingMeters();

            recordingCancellation = null;
            activeRecordingDevice = null;
            recordingStopState = null;
            IsRecording = false;

            ClearRecordingPause();
            ClearRecordingCheckpoints();
            StopCommand.NotifyCanExecuteChanged();
            RefreshDevicesAfterRecording();
        }
    }

    // Stop recording

    private bool CanStop()
    {
        return recordingCancellation is { IsCancellationRequested: false };
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        RequestRecordingStop(RecordingStopReason.UserRequested);
    }

    // Centralised recording stop handling

    private void RequestRecordingStop(RecordingStopReason reason, string message = "")
    {
        if (!CanStop())
            return;

        var state = recordingStopState;
        var cancellation = recordingCancellation;

        if (state == null || cancellation == null)
            return;

        if (!state.TryRequestStop(reason, message))
            return;

        StatusMessage = reason switch
        {
            RecordingStopReason.DeviceDisconnected => "Recording device disconnected...",
            RecordingStopReason.DeviceDisabled => "Recording device disabled...",
            RecordingStopReason.DeviceUnavailable => "Recording device unavailable...",
            RecordingStopReason.InsufficientStorage => "Low disk space - stopping recording...",
            RecordingStopReason.StorageError => "Storage error - stopping recording...",

            _ => "Stopping recording..."
        };

        cancellation.Cancel();
        metronome?.EndLinked();

        StopCommand.NotifyCanExecuteChanged();
        PauseRecordingCommand.NotifyCanExecuteChanged();
        RefreshTransportCommands();
    }
}