using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Catbird.Models;
using Catbird.Services.Audio;
using Catbird.ViewModels;
using SkiaSharp.Views.Desktop;

namespace Catbird.Controls.Workspace;

public partial class AudioWorkspace : UserControl
{
    private readonly WaveformDataService waveformService = new();
    private readonly AudioStorageService storageService = new();

    private readonly WaveformViewportService viewportService = new();

    private WaveformViewport? viewport;

    private CancellationTokenSource? viewportCancellation;

    private WaveformRenderer? renderer;
    private WaveformData? audio;
    private MainViewModel? viewModel;

    private CancellationTokenSource? loadCancellation;

    private bool isSelecting;
    private double selectionAnchor;

    public AudioWorkspace()
    {
        InitializeComponent();

        Loaded += AudioWorkspace_Loaded;
        Unloaded += AudioWorkspace_Unloaded;
        DataContextChanged += AudioWorkspace_DataContextChanged;
        WaveformCanvas.SizeChanged += WaveformCanvas_SizeChanged;
    }

    // Initialisation

    private async void AudioWorkspace_Loaded(
        object sender, RoutedEventArgs e)
    {
        renderer ??= new WaveformRenderer();

        AttachViewModel(DataContext as MainViewModel);

        await LoadActiveSessionAsync();
    }

    private void AudioWorkspace_Unloaded(object sender, RoutedEventArgs e)
    {
        loadCancellation?.Cancel();
        viewportCancellation?.Cancel();

        viewport = null;
        AttachViewModel(null);

        renderer?.Dispose();
        renderer = null;

        audio = null;
    }

    private async void AudioWorkspace_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        AttachViewModel(e.NewValue as MainViewModel);

        await LoadActiveSessionAsync();
    }

    // Connect ViewModel events

    private void AttachViewModel(MainViewModel? nextViewModel)
    {
        if (viewModel == nextViewModel)
            return;

        if (viewModel != null)
        {
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            viewModel.AudioChanged -= ViewModel_AudioChanged;
        }

        viewModel = nextViewModel;

        if (viewModel != null)
        {
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.AudioChanged += ViewModel_AudioChanged;
        }
    }

    private async void ViewModel_AudioChanged(object? sender, EventArgs e)
    {
        await LoadActiveSessionAsync();
    }

    // Load audio from disk

    private async Task LoadActiveSessionAsync()
    {
        loadCancellation?.Cancel();
        viewportCancellation?.Cancel();
        viewport = null;
        using var cancellation = new CancellationTokenSource();

        loadCancellation = cancellation;

        isSelecting = false;

        if (WaveformCanvas.IsMouseCaptured)
            WaveformCanvas.ReleaseMouseCapture();

        audio = null;

        viewModel?.SetWaveformPeak(0);
        renderer?.InvalidateCache();
        WaveformCanvas.InvalidateVisual();

        var vm = viewModel;

        try
        {
            if (vm?.ActiveSession == null)
                return;

            var session = vm.ActiveSession;

            vm.HasAudio = false;

            // Live recordings use the in-memory waveform preview

            if (vm.IsRecording || session.IsRecording)
            {
                WaveformCanvas.InvalidateVisual();

                return;
            }

            if (!File.Exists(session.AudioPath))
            {
                vm.StatusMessage = session.HasAudio
                    ? "Recording file missing"
                    : "Ready";

                return;
            }

            storageService.RefreshSession(session);

            if (!session.HasAudio)
            {
                vm.Duration = TimeSpan.Zero;
                vm.StatusMessage = "Empty recording";
                return;
            }

            vm.StatusMessage = "Loading waveform...";

            var format = storageService.GetFormat(session);

            var result = await waveformService.LoadAsync(
                session.AudioPath,
                format,
                cancellation.Token);

            if (cancellation.IsCancellationRequested ||
                vm.ActiveSession != session ||
                viewModel != vm)
            {
                return;
            }

            audio = result;
            vm.SetWaveformPeak(result.MaximumAmplitude);
            RequestViewport();

            vm.Duration = result.Duration;
            vm.SampleRate = result.SampleRate;
            vm.Channels = session.Channels;
            vm.HasAudio = result.TotalFrames > 0;

            // Keep restored positions inside the recording

            vm.CurrentPosition = ClampTime(session.CurrentPosition, result.Duration);
            vm.SelectionStart = ClampTime(session.SelectionStart, result.Duration);
            vm.SelectionEnd = ClampTime(session.SelectionEnd, result.Duration);

            vm.StatusMessage = storageService.GetIncompleteBytes(session) > 0
                ? "Incomplete final frame detected"
                : "Ready";

            renderer?.InvalidateCache();

            WaveformCanvas.InvalidateVisual();
        }
        catch (OperationCanceledException)
        {
            // Another recording was selected.
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested && vm != null)
            {
                vm.StatusMessage = $"Unable to load audio: {ex.Message}";
                vm.HasAudio = false;
            }
        }
        finally
        {
            if (loadCancellation == cancellation)
                loadCancellation = null;
        }
    }

    private static TimeSpan ClampTime(TimeSpan value, TimeSpan duration)
    {
        long ticks = Math.Clamp(value.Ticks, 0L, duration.Ticks);

        return TimeSpan.FromTicks(ticks);
    }

    // Update workspace

    private async void ViewModel_PropertyChanged(
    object? sender, PropertyChangedEventArgs e)
    {
        // Update the display when recording starts, pauses or stops

        if (e.PropertyName is nameof(MainViewModel.IsRecording)
            or nameof(MainViewModel.IsPaused))
        {
            if (viewModel?.IsRecording != true)
                renderer?.ClearLivePreview();

            WaveformCanvas.InvalidateVisual();

            return;
        }

        if (e.PropertyName == nameof(MainViewModel.ActiveSession))
        {
            await LoadActiveSessionAsync();
            return;
        }

        // Vertical zoom only requires a redraw

        if (e.PropertyName == nameof(MainViewModel.VerticalZoom))
        {
            WaveformCanvas.InvalidateVisual();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.ZoomLevel)
            or nameof(MainViewModel.ScrollPosition))
        {
            RequestViewport();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.CurrentPosition)
            or nameof(MainViewModel.SelectionStart)
            or nameof(MainViewModel.SelectionEnd))
        {
            WaveformCanvas.InvalidateVisual();
        }
    }

    // Render waveform

    private void WaveformCanvas_PaintSurface(
        object? sender, SKPaintSurfaceEventArgs e)
    {
        if (renderer == null || viewModel == null)
            return;

        float width = (float)WaveformCanvas.ActualWidth;
        float height = (float)WaveformCanvas.ActualHeight;

        if (width <= 0 || height <= 0)
            return;

        var canvas = e.Surface.Canvas;

        canvas.Save();

        try
        {
            canvas.Scale(
                e.Info.Width / width,
                e.Info.Height / height);

            renderer.VerticalZoom = viewModel.VerticalZoom;

            // Live recording preview

            if (viewModel.IsRecording &&
                viewModel.LiveWaveform is { } liveWaveform)
            {
                renderer.RenderLive(
                    canvas,
                    width,
                    height,
                    liveWaveform,
                    viewModel.IsPaused);

                return;
            }

            // Existing completed recording renderer

            renderer.Render(
                canvas,
                width,
                height,
                audio,
                viewModel.CurrentPosition.TotalSeconds,
                viewModel.SelectionStart.TotalSeconds,
                viewModel.SelectionEnd.TotalSeconds,
                viewModel.ZoomLevel,
                viewModel.ScrollPosition,
                viewport);
        }
        finally
        {
            canvas.Restore();
        }
    }

    // Begin selection

    // Position the cursor, seek playback or begin a selection

    private void WaveformCanvas_MouseLeftButtonDown(
        object sender, MouseButtonEventArgs e)
    {
        if (audio == null ||
            viewModel == null ||
            viewModel.IsRecording)
        {
            return;
        }

        Point position = e.GetPosition(WaveformCanvas);

        if (position.X < WaveformRenderer.LabelWidth)
            return;

        if (WaveformCanvas.ActualWidth <= WaveformRenderer.LabelWidth)
            return;

        Focus();

        double seconds = GetTimeFromPosition(position.X);

        TimeSpan time = TimeSpan.FromSeconds(seconds);

        // Reposition active or paused playback

        if (viewModel.IsPlaying)
        {
            viewModel.SeekToPosition(time);

            WaveformCanvas.InvalidateVisual();

            e.Handled = true;

            return;
        }

        // Begin a normal selection while stopped

        selectionAnchor = seconds;

        viewModel.CurrentPosition = time;

        viewModel.SelectionStart = time;

        viewModel.SelectionEnd = time;

        isSelecting = WaveformCanvas.CaptureMouse();

        e.Handled = true;
    }

    // Drag selection

    private void WaveformCanvas_MouseMove(
        object sender, MouseEventArgs e)
    {
        if (!isSelecting || viewModel == null)
            return;

        double time = GetTimeFromPosition(e.GetPosition(WaveformCanvas).X);

        UpdateSelection(time);

        viewModel.CurrentPosition = TimeSpan.FromSeconds(time);
    }

    // Complete selection

    private void WaveformCanvas_MouseLeftButtonUp(
        object sender, MouseButtonEventArgs e)
    {
        if (!isSelecting || viewModel == null)
            return;

        double time = GetTimeFromPosition(e.GetPosition(WaveformCanvas).X);

        UpdateSelection(time);

        isSelecting = false;

        WaveformCanvas.ReleaseMouseCapture();

        viewModel.CurrentPosition = viewModel.SelectionStart;

        e.Handled = true;
    }

    private void WaveformCanvas_LostMouseCapture(
        object sender, MouseEventArgs e)
    {
        isSelecting = false;
    }

    private void UpdateSelection(double time)
    {
        if (viewModel == null)
            return;

        viewModel.SelectionStart = TimeSpan.FromSeconds(Math.Min(selectionAnchor, time));
        viewModel.SelectionEnd = TimeSpan.FromSeconds(Math.Max(selectionAnchor, time));
    }

    // Convert mouse coordinates to original audio frames

    private double GetTimeFromPosition(double x)
    {
        if (audio == null || viewModel == null)
            return 0;

        double width = WaveformCanvas.ActualWidth - WaveformRenderer.LabelWidth;

        if (width <= 0)
            return 0;

        double ratio = Math.Clamp((x - WaveformRenderer.LabelWidth) / width, 0, 1);
        double visibleDuration = audio.DurationSeconds / viewModel.ZoomLevel;
        double time = viewModel.ScrollPosition + ratio * visibleDuration;

        long frame = (long)Math.Round(time * audio.SampleRate);

        frame = Math.Clamp(frame, 0L, audio.TotalFrames);

        return (double)frame / audio.SampleRate;
    }

    // Mouse-wheel waveform navigation

    private void WaveformCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (viewModel == null || isSelecting)
            return;

        if (viewModel.IsRecording)
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift))
                == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                double factor = Math.Pow(1.25, e.Delta / 120.0);

                viewModel.AdjustVerticalZoom(factor);

                e.Handled = true;
            }

            return;
        }

        if (audio == null)
            return;

        Point position = e.GetPosition(WaveformCanvas);

        double width = WaveformCanvas.ActualWidth - WaveformRenderer.LabelWidth;

        if (width <= 0)
            return;

        // Ctrl + Shift + wheel adjusts waveform height

        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift))
            == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            double factor = Math.Pow(1.25, e.Delta / 120.0);

            viewModel.AdjustVerticalZoom(factor);

            e.Handled = true;

            return;
        }

        // Ctrl + wheel zooms towards the mouse position

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            double anchor = Math.Clamp((position.X - WaveformRenderer.LabelWidth) / width, 0, 1);
            double factor = Math.Pow(1.25, e.Delta / 120.0);

            viewModel.ZoomAtPosition(factor, anchor);

            e.Handled = true;

            return;
        }

        // Shift + wheel scrolls horizontally

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            double direction = -e.Delta / 120.0;
            double amount = direction * viewModel.ScrollStep;

            viewModel.ScrollHorizontal(amount);

            e.Handled = true;
        }
    }

    // Reload waveform detail after resizing

    private void WaveformCanvas_SizeChanged(
        object sender, SizeChangedEventArgs e)
    {
        RequestViewport();
    }

    // Request the visible section of audio

    private async void RequestViewport()
    {
        viewportCancellation?.Cancel();

        if (viewModel?.IsRecording == true)
        {
            viewport = null;

            WaveformCanvas.InvalidateVisual();

            return;
        }

        viewport = null;

        WaveformCanvas.InvalidateVisual();

        var vm = viewModel;

        var session = vm?.ActiveSession;

        var currentAudio = audio;

        if (vm == null ||
            session == null ||
            currentAudio == null ||
            !vm.HasAudio ||
            !IsLoaded)
        {
            return;
        }

        double width =
            WaveformCanvas.ActualWidth - WaveformRenderer.LabelWidth;

        if (width <= 0)
            return;

        using var cancellation = new CancellationTokenSource();

        viewportCancellation = cancellation;

        try
        {
            // Wait briefly for rapid scrolling or zooming to settle

            await Task.Delay(65, cancellation.Token);

            long startFrame = (long)Math.Floor(
                vm.ScrollPosition * currentAudio.SampleRate);

            long endFrame = (long)Math.Ceiling(
                (vm.ScrollPosition + vm.VisibleDuration)
                * currentAudio.SampleRate);

            var format = storageService.GetFormat(session);

            var result = await viewportService.LoadAsync(
                session.AudioPath,
                format,
                currentAudio.TotalFrames,
                startFrame,
                endFrame,
                (int)width,
                cancellation.Token);

            if (cancellation.IsCancellationRequested ||
                vm.ActiveSession != session ||
                audio != currentAudio ||
                !IsLoaded)
            {
                return;
            }

            viewport = result;

            WaveformCanvas.InvalidateVisual();
        }
        catch (OperationCanceledException)
        {
            // A more recent navigation request replaced this one.
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Viewport loading failed: {ex.Message}");
            }
        }
        finally
        {
            if (viewportCancellation == cancellation)
                viewportCancellation = null;
        }
    }
}