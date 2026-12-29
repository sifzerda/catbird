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
    private readonly System.Windows.Threading.DispatcherTimer viewportTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(65)
    };

    private WaveformRenderer? renderer;
    private WaveformData? audio;
    private MainViewModel? viewModel;

    private CancellationTokenSource? loadCancellation;

    private bool isSelecting;
    private double selectionAnchor;

    public AudioWorkspace()
    {
        InitializeComponent();

        viewportTimer.Tick += LoadViewport;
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
        CancelViewport();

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
            viewModel.EditingTimelineChanged -= ViewModel_EditingTimelineChanged;
        }

        viewModel = nextViewModel;

        if (viewModel != null)
        {
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.AudioChanged += ViewModel_AudioChanged;
            viewModel.EditingTimelineChanged += ViewModel_EditingTimelineChanged;
        }
    }

    private async void ViewModel_AudioChanged(object? sender, EventArgs e)
    {
        await LoadActiveSessionAsync();
    }

    // Refresh the waveform after an edit, undo or redo

    private async void ViewModel_EditingTimelineChanged(
        object? sender, EventArgs e)
    {
        if (viewModel == null || viewModel.IsRecording)
            return;

        await LoadActiveSessionAsync(preserveEditingView: true);
    }

    // Load audio from disk

    // Load original or edited audio into the workspace

    private async Task LoadActiveSessionAsync(
        bool preserveEditingView = false)
    {
        loadCancellation?.Cancel();
        CancelViewport();

        viewport = null;

        using var cancellation = new CancellationTokenSource();

        loadCancellation = cancellation;

        isSelecting = false;

        if (WaveformCanvas.IsMouseCaptured)
            WaveformCanvas.ReleaseMouseCapture();

        audio = null;

        if (!preserveEditingView)
            viewModel?.SetWaveformPeak(0);

        renderer?.InvalidateCache();
        WaveformCanvas.InvalidateVisual();

        var vm = viewModel;

        try
        {
            if (vm?.ActiveSession == null)
                return;

            var session = vm.ActiveSession;

            // Live recording uses the existing preview buffer

            if (vm.IsRecording || session.IsRecording)
            {
                WaveformCanvas.InvalidateVisual();
                return;
            }

            if (!preserveEditingView)
                vm.HasAudio = false;

            if (!File.Exists(session.AudioPath))
            {
                vm.HasAudio = false;

                vm.StatusMessage = session.HasAudio
                    ? "Recording file missing"
                    : "Ready";

                return;
            }

            // Keep physical recording metadata separate from edited audio

            if (!preserveEditingView)
                storageService.RefreshSession(session);

            var editState = vm.ActiveEditState;

            var timeline = editState?.SessionId == session.Id
                ? editState.Timeline
                : null;

            bool useEditedTimeline =
                timeline != null && editState?.IsOriginal == false;

            long totalFrames = useEditedTimeline
                ? timeline!.TotalFrames
                : session.FrameCount;

            // The original recording may still exist after deleting all audio

            if (totalFrames <= 0)
            {
                vm.HasAudio = false;
                vm.Duration = TimeSpan.Zero;
                vm.CurrentPosition = TimeSpan.Zero;
                vm.SelectionStart = TimeSpan.Zero;
                vm.SelectionEnd = TimeSpan.Zero;
                vm.ScrollPosition = 0;

                vm.StatusMessage = "Empty recording";

                renderer?.InvalidateCache();
                WaveformCanvas.InvalidateVisual();

                return;
            }

            WaveformData result;

            if (useEditedTimeline)
            {
                vm.StatusMessage = "Updating edited waveform...";

                result = await waveformService.LoadTimelineAsync(
                    session,
                    timeline!,
                    cancellation.Token);
            }
            else
            {
                vm.StatusMessage = "Loading waveform...";

                var format = storageService.GetFormat(session);

                result = await waveformService.LoadAsync(
                    session.AudioPath,
                    format,
                    cancellation.Token);
            }

            // Ignore outdated results after navigation or additional edits

            if (cancellation.IsCancellationRequested ||
                viewModel != vm ||
                vm.ActiveSession != session ||
                vm.ActiveEditState != editState ||
                !ReferenceEquals(editState?.Timeline, timeline) ||
                vm.IsRecording ||
                session.IsRecording)
            {
                return;
            }

            audio = result;

            vm.Duration = result.Duration;
            vm.SampleRate = result.SampleRate;
            vm.Channels = session.Channels;
            vm.HasAudio = result.TotalFrames > 0;

            // Preserve vertical zoom when editing

            if (!preserveEditingView)
                vm.SetWaveformPeak(result.MaximumAmplitude);

            // Preserve the current editor selection after edits

            if (preserveEditingView)
            {
                vm.CurrentPosition = ClampTime(
                    vm.CurrentPosition, result.Duration);

                vm.SelectionStart = ClampTime(
                    vm.SelectionStart, result.Duration);

                vm.SelectionEnd = ClampTime(
                    vm.SelectionEnd, result.Duration);
            }
            else
            {
                // Restore the selected recording's saved positions

                vm.CurrentPosition = ClampTime(
                    session.CurrentPosition, result.Duration);

                vm.SelectionStart = ClampTime(
                    session.SelectionStart, result.Duration);

                vm.SelectionEnd = ClampTime(
                    session.SelectionEnd, result.Duration);
            }

            // Prevent scrolling beyond the edited duration

            double maximumScroll = Math.Max(
                0,
                result.Duration.TotalSeconds - vm.VisibleDuration);

            vm.ScrollPosition = Math.Clamp(
                vm.ScrollPosition, 0, maximumScroll);

            vm.StatusMessage = storageService.GetIncompleteBytes(session) > 0
                ? "Incomplete final frame detected"
                : "Ready";

            renderer?.InvalidateCache();

            RequestViewport();
        }
        catch (OperationCanceledException)
        {
            // A newer waveform request replaced this one.
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested && vm != null && viewModel == vm)
            {
                vm.StatusMessage = $"Unable to load waveform: {ex.Message}";

                if (!preserveEditingView)
                    vm.HasAudio = false;

                System.Diagnostics.Debug.WriteLine($"Waveform loading failed: {ex}");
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

    private async void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Update the display when recording starts, pauses or stops

        if (e.PropertyName is nameof(MainViewModel.IsRecording)
            or nameof(MainViewModel.IsPaused))
        {
            if (viewModel?.IsRecording == true)
            {
                CancelViewport();
                viewport = null;
            }
            else renderer?.ClearLivePreview();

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

    private void WaveformCanvas_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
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
            canvas.Scale(e.Info.Width / width, e.Info.Height / height);

            renderer.VerticalZoom = viewModel.VerticalZoom;

            // Live recording preview

            if (viewModel.IsRecording &&
                viewModel.LiveWaveform is { } liveWaveform)
            {
                renderer.RenderLive(canvas, width, height, liveWaveform, viewModel.IsPaused);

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

    private void WaveformCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (audio == null || viewModel == null || viewModel.IsRecording)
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

    private void WaveformCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!isSelecting || viewModel == null)
            return;

        double time = GetTimeFromPosition(e.GetPosition(WaveformCanvas).X);

        UpdateSelection(time);

        viewModel.CurrentPosition = TimeSpan.FromSeconds(time);
    }

    // Complete selection

    private void WaveformCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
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

    private void CancelViewport()
    {
        viewportTimer.Stop();
        viewportCancellation?.Cancel();
    }

    private void RequestViewport()
    {
        CancelViewport();
        viewport = null;
        WaveformCanvas.InvalidateVisual();

        if (IsLoaded && audio != null && viewModel is { IsRecording: false, HasAudio: true })
            viewportTimer.Start();
    }

    // One delay per workspace. Capture current state only when navigation settles.
    private async void LoadViewport(object? sender, EventArgs e)
    {
        viewportTimer.Stop();
        var vm = viewModel;

        var session = vm?.ActiveSession;

        var currentAudio = audio;

        if (vm == null ||
            session == null ||
            currentAudio == null ||
            vm.IsRecording ||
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
            long startFrame = (long)Math.Floor(
                vm.ScrollPosition * currentAudio.SampleRate);

            long endFrame = (long)Math.Ceiling(
                (vm.ScrollPosition + vm.VisibleDuration)
                * currentAudio.SampleRate);

            var format = storageService.GetFormat(session);

            var state = vm.ActiveEditState;
            var timeline = state?.Timeline;
            var result = state != null && state.SessionId == session.Id && !state.IsOriginal
                ? await viewportService.LoadTimelineAsync(session, state.Timeline,
                    startFrame, endFrame, (int)width, cancellation.Token)
                : await viewportService.LoadAsync(
                session.AudioPath,
                format,
                currentAudio.TotalFrames,
                startFrame,
                endFrame,
                (int)width,
                cancellation.Token);

            if (cancellation.IsCancellationRequested ||
                vm.ActiveSession != session ||
                viewModel != vm || vm.ActiveEditState != state ||
                !ReferenceEquals(state?.Timeline, timeline) ||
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
