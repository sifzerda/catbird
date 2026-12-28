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
            MessageBox.Show(
                "Select a recording device and audio format first.",
                "Catbird - Recording",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        if (!RecordingServiceFactory.IsSupported(device.Host))
        {
            MessageBox.Show(
                "The selected audio host does not support recording.",
                "Catbird - Recording",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        if (format.Channels is not (1 or 2))
        {
            MessageBox.Show(
                "Select a mono or stereo recording format.",
                "Catbird - Recording",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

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

        string? stopReason = null;

        try
        {
            IsRecording = true;

            recordingCancellation = cancellation;

            activeRecorder = recorder;

            recorder.PauseController.Reset();

            IsPaused = false;

            StopCommand.NotifyCanExecuteChanged();
            PauseRecordingCommand.NotifyCanExecuteChanged();

            SaveWorkspaceState();

            // Create an independent recording session

            session = sessionManager.CreateSession();

            session.Name = $"Recording {DateTime.Now:yyyy-MM-dd HH-mm-ss}";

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

                // Check available storage every five seconds

                if (++storageCheckCounter < 125)
                    return;

                storageCheckCounter = 0;

                try
                {
                    TimeSpan available = audioStorageService.GetRemainingRecordingTime(session);

                    if (available <= TimeSpan.FromSeconds(15))
                    {
                        stopReason = "Recording stopped due to low disk space.";
                        cancellation.Cancel();
                    }
                }
                catch (Exception ex)
                {
                    stopReason = $"Storage check failed. {ex.Message}";
                    cancellation.Cancel();
                }
            };

            timer.Start();

            // Capture and write audio away from the UI thread

            await Task.Run(async () =>
            {
                using var writer = audioStorageService.CreateWriter(session);

                RegisterRecordingDiagnostics(session, writer.Diagnostics);

                await recorder.RecordAsync(device, session, writer, cancellation.Token);
            });

            timer.Stop();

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
                StatusMessage = "Recording complete";
                AudioChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                StatusMessage = "No audio received";
            }

            if (stopReason != null)
            {
                MessageBox.Show(
                    stopReason,
                    "Catbird - Recording",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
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

            MessageBox.Show(
                ex.Message,
                "Catbird - Recording Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            timer.Stop();

            UpdateRecordingMeters(recorder.LevelMeter);

            StopRecordingMeters();

            recordingCancellation = null;

            IsRecording = false;

            ClearRecordingPause();

            StopCommand.NotifyCanExecuteChanged();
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
        if (!CanStop())
            return;

        StatusMessage = "Stopping recording...";

        recordingCancellation?.Cancel();

        StopCommand.NotifyCanExecuteChanged();

        PauseRecordingCommand.NotifyCanExecuteChanged();
    }
}