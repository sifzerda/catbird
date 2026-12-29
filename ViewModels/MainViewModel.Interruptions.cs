using System.Windows;
using Catbird.Models;
using Catbird.Services.Audio.Recording;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    // Preserve audio after an unexpected device stop

    private void HandleRecordingInterruption(
        RecordingSession session,
        RecordingDeviceException exception)
    {
        var interruptionService =
            new RecordingInterruptionService(audioStorageService);

        try
        {
            long frames = interruptionService.InspectRecording(session);

            session.FrameCount = frames;
            session.IsRecording = false;
            session.HasUnsavedChanges = frames > 0;

            sessionStorage.SaveMetadata(session);
        }
        catch (Exception ex)
        {
            session.IsRecording = false;
            session.RequiresRecovery = true;
            session.RecoveryMessage = ex.Message;
            session.HasUnsavedChanges = true;

            StatusMessage = "Recording requires recovery";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                $"The recording device stopped unexpectedly.\n\n" +
                $"{exception.Message}\n\n" +
                $"Catbird could not safely finalise the recording.\n\n" +
                $"{ex.Message}\n\n" +
                "The session has been retained for recovery.",
                "Catbird - Recording Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        IsRecording = false;

        ClearRecordingPause();

        if (ActiveSession == session)
        {
            Duration = session.Duration;

            CurrentPosition = TimeSpan.Zero;

            SelectionStart = TimeSpan.Zero;
            SelectionEnd = TimeSpan.Zero;

            HasAudio = session.FrameCount > 0;

            if (HasAudio)
                AudioChanged?.Invoke(this, EventArgs.Empty);
        }

        if (session.FrameCount == 0)
        {
            StatusMessage = "Recording interrupted before audio was received";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                "The recording device stopped before any audio was captured.",
                "Catbird - Recording Interrupted",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        StatusMessage = "Recording interrupted - audio preserved";

        global::Catbird.Views.CatbirdDialog.ShowMessage(
            $"The recording device stopped unexpectedly.\n\n" +
            $"{exception.Message}\n\n" +
            $"Recording: {session.Name}\n" +
            $"Duration: {session.Duration:hh\\:mm\\:ss\\.fff}\n" +
            $"Frames preserved: {session.FrameCount:N0}\n\n" +
            "Your captured audio has been preserved in Catbird.\n" +
            "The recording remains unsaved and available for editing.",
            "Catbird - Recording Interrupted",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}