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

        if (audio == null)
            SetAudio(DemoAudioGenerator.Generate());

        WaveformCanvas.InvalidateVisual();
    }

    private void AudioWorkspace_Unloaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(null);

        renderer?.Dispose();
        renderer = null;
    }

    private void AudioWorkspace_DataContextChanged(
        object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
            AttachViewModel(e.NewValue as MainViewModel);
    }

    private void AttachViewModel(MainViewModel? nextViewModel)
    {
        if (viewModel == nextViewModel)
            return;

        if (viewModel != null)
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;

        viewModel = nextViewModel;

        if (viewModel != null)
        {
            viewModel.PropertyChanged += ViewModel_PropertyChanged;

            if (audio != null)
            {
                viewModel.Duration = audio.Duration;
                viewModel.SampleRate = audio.SampleRate;
                viewModel.Channels = 2;
                viewModel.HasAudio = audio.FrameCount > 0;
            }
        }
    }

    // Redraw when selection or playback position changes

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.CurrentPosition)
            or nameof(MainViewModel.SelectionStart)
            or nameof(MainViewModel.SelectionEnd))
        {
            WaveformCanvas.InvalidateVisual();
        }
    }

    // Load audio
    public void SetAudio(AudioBuffer buffer)
    {
        audio = buffer;

        renderer?.InvalidateCache();

        if (viewModel != null)
        {
            viewModel.Duration = buffer.Duration;
            viewModel.SampleRate = buffer.SampleRate;
            viewModel.Channels = 2;
            viewModel.HasAudio = buffer.FrameCount > 0;

            viewModel.CurrentPosition = TimeSpan.Zero;
            viewModel.SelectionStart = TimeSpan.Zero;
            viewModel.SelectionEnd = TimeSpan.Zero;

            viewModel.StatusMessage = "Demo audio loaded";
        }

        WaveformCanvas.InvalidateVisual();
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

    private void WaveformCanvas_MouseMove(object sender, MouseEventArgs e)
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

    // Convert mouse coordinates to audio time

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