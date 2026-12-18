using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Carbon.Models;
using Carbon.Utilities;
using Carbon.ViewModels;
using SkiaSharp.Views.Desktop;

namespace Carbon.Controls.Workspace;

public partial class AudioWorkspace : UserControl
{
    private WaveformRenderer? renderer;
    private AudioBuffer? audio;
    private MainViewModel? viewModel;

    private AudioBuffer? demoAudio;

    private bool isSelecting;
    private double selectionAnchor;

    public AudioWorkspace()
    {
        InitializeComponent();

        Loaded += AudioWorkspace_Loaded;
        Unloaded += AudioWorkspace_Unloaded;
        DataContextChanged += AudioWorkspace_DataContextChanged;
    }

    // Initialisation

    private void AudioWorkspace_Loaded(object sender, RoutedEventArgs e)
    {
        renderer ??= new WaveformRenderer();

        AttachViewModel(DataContext as MainViewModel);

        LoadActiveSession();
    }

    private void AudioWorkspace_Unloaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(null);

        renderer?.Dispose();
        renderer = null;

        audio = null;
        demoAudio = null;
    }

    private void AudioWorkspace_DataContextChanged(
        object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        AttachViewModel(e.NewValue as MainViewModel);

        LoadActiveSession();
    }

    private void AttachViewModel(MainViewModel? nextViewModel)
    {
        if (viewModel == nextViewModel)
            return;

        if (viewModel != null)
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;

        viewModel = nextViewModel;

        if (viewModel != null)
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    // Session loading

    private void LoadActiveSession()
    {
        isSelecting = false;

        if (WaveformCanvas.IsMouseCaptured)
            WaveformCanvas.ReleaseMouseCapture();

        audio = null;

        renderer?.InvalidateCache();

        if (viewModel?.ActiveSession == null)
        {
            WaveformCanvas.InvalidateVisual();
            return;
        }

        var session = viewModel.ActiveSession;

        if (session.IsDemo)
        {
            demoAudio ??= DemoAudioGenerator.Generate();

            audio = demoAudio;

            viewModel.Duration = audio.Duration;
            viewModel.SampleRate = audio.SampleRate;
            viewModel.Channels = 2;
            viewModel.HasAudio = true;
            viewModel.StatusMessage = "Demo audio loaded";
        }
        else
        {
            viewModel.HasAudio = false;

            viewModel.StatusMessage = session.HasAudio
                ? "Audio loading pending"
                : "Ready";
        }

        WaveformCanvas.InvalidateVisual();
    }

    // ViewModel changes

    private void ViewModel_PropertyChanged(
        object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveSession))
        {
            LoadActiveSession();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.CurrentPosition)
            or nameof(MainViewModel.SelectionStart)
            or nameof(MainViewModel.SelectionEnd))
        {
            WaveformCanvas.InvalidateVisual();
        }
    }

    // Rendering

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

        canvas.Scale(e.Info.Width / width, e.Info.Height / height);

        renderer.Render(
            canvas,
            width,
            height,
            audio,
            viewModel.CurrentPosition.TotalSeconds,
            viewModel.SelectionStart.TotalSeconds,
            viewModel.SelectionEnd.TotalSeconds);

        canvas.Restore();
    }

    // Begin selection

    private void WaveformCanvas_MouseLeftButtonDown(
        object sender, MouseButtonEventArgs e)
    {
        if (audio == null || viewModel == null)
            return;

        Point position = e.GetPosition(WaveformCanvas);

        if (position.X < WaveformRenderer.LabelWidth)
            return;

        Focus();

        selectionAnchor = GetTimeFromPosition(position.X);

        TimeSpan time = TimeSpan.FromSeconds(selectionAnchor);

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

    // Convert mouse position into audio time

    private double GetTimeFromPosition(double x)
    {
        if (audio == null)
            return 0;

        double width = WaveformCanvas.ActualWidth - WaveformRenderer.LabelWidth;

        if (width <= 0)
            return 0;

        double ratio = Math.Clamp((x - WaveformRenderer.LabelWidth) / width, 0, 1);

        long frame = (long)Math.Round(ratio * audio.FrameCount);

        return (double)frame / audio.SampleRate;
    }
}