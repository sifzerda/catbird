using Catbird.Controls.Workspace;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private double waveformPeak;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VerticalZoomPercentage))]
    private double verticalZoom = WaveformScale.Default;

    public string VerticalZoomPercentage =>
        WaveformScale.FormatPercentage(VerticalZoom);

    // Increase waveform height

    [RelayCommand]
    private void VerticalZoomIn()
    {
        if (!HasAudio && !IsRecording)
            return;

        VerticalZoom = WaveformScale.ZoomIn(VerticalZoom);
    }

    // Decrease waveform height

    [RelayCommand]
    private void VerticalZoomOut()
    {
        if (!HasAudio)
            return;

        VerticalZoom = WaveformScale.ZoomOut(VerticalZoom);
    }

    // Restore original amplitude scale

    [RelayCommand]
    private void ResetVerticalZoom()
    {
        VerticalZoom = WaveformScale.Default;
    }

    // Fit both channels using the largest recorded peak

    [RelayCommand]
    private void FitVerticalZoom()
    {
        if (!HasAudio)
            return;

        VerticalZoom = WaveformScale.Fit(waveformPeak);
    }

    // Mouse wheel zoom

    public void AdjustVerticalZoom(double factor)
    {
        if ((!HasAudio && !IsRecording) ||
            factor <= 0 ||
            !double.IsFinite(factor))
        {
            return;
        }

        VerticalZoom = WaveformScale.Clamp(VerticalZoom * factor);
    }

    // Update peak when a recording is loaded

    public void SetWaveformPeak(double peak)
    {
        waveformPeak = double.IsFinite(peak)
            ? Math.Max(0, peak)
            : 0;

        VerticalZoom = WaveformScale.Default;

        // Automatically enlarge particularly quiet recordings

        if (waveformPeak > 0 && waveformPeak < 0.25)
            VerticalZoom = WaveformScale.Fit(waveformPeak);
    }
}