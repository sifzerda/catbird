using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Catbird.Services.Audio;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly TestRecordingService testRecordingService = new();

    private readonly AudioStorageService audioStorageService = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeDevices))]
    private bool isGeneratingTestAudio;

    public event EventHandler? AudioChanged;

    [RelayCommand]
    private async Task GenerateTestAudioAsync(string? duration)
    {
        if (IsSessionBusy)
            return;

        if (!int.TryParse(duration, out int seconds) || seconds <= 0)
            return;

        try
        {
            IsGeneratingTestAudio = true;

            SaveWorkspaceState();

            // Always create an independent recording

            var session = sessionManager.CreateSession();

            session.Name = $"Test Recording {Sessions.Count}";

            session.SampleRate = 48000;
            session.Channels = 2;
            session.BitsPerSample = 32;
            session.HasUnsavedChanges = true;

            ApplicationTitle = $"{session.Name} - Catbird";

            sessionStorage.SaveMetadata(session);

            // Verify available storage

            TimeSpan requestedDuration = TimeSpan.FromSeconds(seconds);
            TimeSpan remainingTime = audioStorageService.GetRemainingRecordingTime(session);

            if (requestedDuration > remainingTime)
                throw new IOException("Insufficient available disk space.");

            // Generate test audio

            session.IsRecording = true;
            sessionStorage.SaveMetadata(session);
            StatusMessage = "Generating test recording...";

            long frames = await testRecordingService.GenerateAsync(session, seconds);

            session.FrameCount = frames;
            session.IsRecording = false;
            sessionStorage.SaveMetadata(session);

            if (ActiveSession == session)
            {
                Duration = session.Duration;
                SampleRate = session.SampleRate;
                Channels = session.Channels;
                HasAudio = true;

                StatusMessage = "Test recording created";

                AudioChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            if (ActiveSession is { IsRecording: true } interruptedSession)
            {
                interruptedSession.IsRecording = false;
                interruptedSession.RequiresRecovery = true;
                interruptedSession.RecoveryMessage = ex.Message;
            }

            StatusMessage = "Test recording failed";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                ex.Message,
                "Catbird - Test Recording",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsGeneratingTestAudio = false;
        }
    }
}