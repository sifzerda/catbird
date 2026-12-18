using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private const double MinimumZoom = 1.0;
    private double MaximumZoom => Math.Max(1.0, Duration.TotalSeconds * SampleRate / 64.0);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomPercentage))]
    [NotifyPropertyChangedFor(nameof(VisibleDuration))]
    [NotifyPropertyChangedFor(nameof(MaximumScroll))]
    [NotifyPropertyChangedFor(nameof(IsZoomed))]
    [NotifyPropertyChangedFor(nameof(ScrollStep))]
    private double zoomLevel = 1.0;

    [ObservableProperty]
    private double scrollPosition;

    public string ZoomPercentage => $"{ZoomLevel * 100:N0}%";

    public bool IsZoomed => ZoomLevel > MinimumZoom;

    public double VisibleDuration =>
        Duration.TotalSeconds / ZoomLevel;

    public double MaximumScroll =>
        Math.Max(0, Duration.TotalSeconds - VisibleDuration);

    public double ScrollStep => VisibleDuration * 0.1;

    // Refresh navigation when audio duration changes

    partial void OnDurationChanged(TimeSpan value)
    {
        OnPropertyChanged(nameof(VisibleDuration));
        OnPropertyChanged(nameof(MaximumScroll));
        OnPropertyChanged(nameof(ScrollStep));

        ScrollPosition = Math.Clamp(
            ScrollPosition, 0, MaximumScroll);
    }

    // Zoom in

    [RelayCommand]
    private void ZoomIn()
    {
        if (!HasAudio)
            return;

        ZoomAtPosition(2.0, GetCursorAnchor());
    }

    // Zoom out

    [RelayCommand]
    private void ZoomOut()
    {
        if (!HasAudio)
            return;

        ZoomAtPosition(0.5, GetCursorAnchor());
    }

    // Fit entire recording

    [RelayCommand]
    private void FitToWindow()
    {
        ZoomLevel = MinimumZoom;
        ScrollPosition = 0;
    }

    // Zoom to selected audio

    [RelayCommand]
    private void ZoomToSelection()
    {
        if (!HasAudio || !HasSelection)
            return;

        double selectionSeconds = SelectionDuration.TotalSeconds;

        if (selectionSeconds <= 0)
            return;

        double zoom = Duration.TotalSeconds / selectionSeconds;

        ZoomLevel = Math.Clamp(zoom, MinimumZoom, MaximumZoom);

        ScrollPosition = Math.Clamp(
            SelectionStart.TotalSeconds, 0, MaximumScroll);
    }

    // Zoom around a position within the visible waveform

    public void ZoomAtPosition(double factor, double anchor)
    {
        if (!HasAudio || Duration.TotalSeconds <= 0)
            return;

        anchor = Math.Clamp(anchor, 0, 1);

        double originalDuration = VisibleDuration;

        double anchorTime =
            ScrollPosition + originalDuration * anchor;

        double nextZoom = Math.Clamp(
            ZoomLevel * factor, MinimumZoom, MaximumZoom);

        ZoomLevel = nextZoom;

        double nextPosition =
            anchorTime - VisibleDuration * anchor;

        ScrollPosition = Math.Clamp(
            nextPosition, 0, MaximumScroll);
    }

    // Horizontal navigation

    public void ScrollHorizontal(double amount)
    {
        if (!IsZoomed)
            return;

        ScrollPosition = Math.Clamp(
            ScrollPosition + amount, 0, MaximumScroll);
    }

    // Determine playback cursor position within viewport

    private double GetCursorAnchor()
    {
        if (VisibleDuration <= 0)
            return 0.5;

        double relativePosition =
            (CurrentPosition.TotalSeconds - ScrollPosition)
            / VisibleDuration;

        if (relativePosition < 0 || relativePosition > 1)
            return 0.5;

        return relativePosition;
    }
}