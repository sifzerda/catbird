using System.Windows;
using Catbird.Services.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly AudioAnalysisService audioAnalysisService = new();

    [ObservableProperty]
    private bool isAnalysingAudio;

    // Analyse the active recording

    [RelayCommand]
    private async Task AnalyseAudioAsync()
    {
        if (IsSessionBusy || IsAnalysingAudio)
            return;

        var session = ActiveSession;

        if (session == null || session.IsDemo || !HasAudio)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                "Open or create a recording first.",
                "Catbird - Audio Analysis",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        try
        {
            IsAnalysingAudio = true;

            StatusMessage = "Analysing recording...";

            var editState = ActiveEditState;

            var timeline = editState?.SessionId == session.Id
                ? editState.Timeline
                : null;

            var result = timeline != null
                ? await audioAnalysisService.AnalyseTimelineAsync(session, timeline)
                : await audioAnalysisService.AnalyseAsync(session);

            // Ignore results if the user switched recordings or edited the audio

            if (ActiveSession != session ||
                (timeline != null &&
                 !ReferenceEquals(ActiveEditState?.Timeline, timeline)))
            {
                return;
            }

            var analysedDuration = TimeSpan.FromSeconds((double)result.FrameCount / session.SampleRate);

            string gain = result.IsSilent
                ? "Unavailable"
                : $"{result.NormalisationGainDb:+0.00;-0.00;0.00} dB";

            string report =
                $"RECORDING\n\n" +
                $"Name: {session.Name}\n" +
                $"Duration: {analysedDuration}\n" +
                $"Sample rate: {session.SampleRate:N0} Hz\n" +
                $"Channels: {session.Channels}\n" +
                $"Frames: {result.FrameCount:N0}\n\n" +

                $"PEAK LEVELS\n\n" +
                $"Left: {result.LeftPeakDb:F2} dBFS\n" +
                $"Right: {result.RightPeakDb:F2} dBFS\n" +
                $"Maximum: {result.PeakDb:F2} dBFS\n\n" +

                $"AVERAGE RMS LEVELS\n\n" +
                $"Left: {result.LeftRmsDb:F2} dBFS\n" +
                $"Right: {result.RightRmsDb:F2} dBFS\n\n" +

                $"AMPLITUDE\n\n" +
                $"Peak amplitude: {result.Peak:P2}\n" +
                $"Samples at or above full scale: {result.ClippedSamples:N0}\n" +
                $"Silent: {(result.IsSilent ? "Yes" : "No")}\n\n" +

                $"NORMALISATION\n\n" + $"Gain required for -1 dBFS: {gain}";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                report,
                "Catbird - Audio Analysis",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                ex.Message,
                "Catbird - Analysis Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsAnalysingAudio = false;

            if (!IsSessionBusy)
                StatusMessage = "Ready";
        }
    }
}