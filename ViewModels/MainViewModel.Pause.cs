using Catbird.Services.Audio.Recording;
using CommunityToolkit.Mvvm.Input;
using Catbird.Services.Audio;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private IAudioRecordingService? activeRecorder;
    public LiveWaveformBuffer? LiveWaveform => activeRecorder?.LiveWaveform;
    // Determine whether recording can be paused

    private bool CanPauseRecording()
    {
        return IsRecording &&
               activeRecorder != null &&
               recordingCancellation is
               {
                   IsCancellationRequested: false
               };
    }

    // Toggle recording pause and resume

    [RelayCommand(CanExecute = nameof(CanPauseRecording))]
    private void PauseRecording()
    {
        if (!CanPauseRecording() || activeRecorder == null)
            return;

        if (IsPaused)
            ResumeRecording();
        else
            PauseCurrentRecording();
    }

    // Pause the active recording

    private void PauseCurrentRecording()
    {
        if (activeRecorder == null)
            return;

        activeRecorder.PauseController.Pause();
        metronome?.PauseLinked(true);

        IsPaused = true;

        StopRecordingMeters();

        StatusMessage = "Recording paused";

        PauseRecordingCommand.NotifyCanExecuteChanged();
    }

    // Resume recording into the same session

    private void ResumeRecording()
    {
        if (activeRecorder == null)
            return;

        // Clear any residual meter peaks

        activeRecorder.LevelMeter.Read();

        activeRecorder.PauseController.Resume();
        metronome?.PauseLinked(false);

        IsPaused = false;

        StatusMessage = "Recording...";

        PauseRecordingCommand.NotifyCanExecuteChanged();
    }

    // Restore transport controls after recording

    private void ClearRecordingPause()
    {
        activeRecorder = null;

        IsPaused = false;

        PauseRecordingCommand.NotifyCanExecuteChanged();
    }
}