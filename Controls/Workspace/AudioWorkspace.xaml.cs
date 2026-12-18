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

    private bool isSelecting;

    private double selectionAnchor;
    private double selectionStart;
    private double selectionEnd;
    private double cursorPosition;

    public AudioWorkspace()
    {
        InitializeComponent();

        Loaded += AudioWorkspace_Loaded;
        Unloaded += AudioWorkspace_Unloaded;
    }

    // Initialise workspace

    private void AudioWorkspace_Loaded(object sender, RoutedEventArgs e)
    {
        renderer ??= new WaveformRenderer();

        if (audio == null)
        {
            SetAudio(DemoAudioGenerator.Generate());
        }

        WaveformCanvas.InvalidateVisual();
    }

    private void AudioWorkspace_Unloaded(object sender, RoutedEventArgs e)
    {
        renderer?.Dispose();
        renderer = null;
    }

    // Load audio into the workspace

    public void SetAudio(AudioBuffer buffer)
    {
        audio = buffer;

        cursorPosition = 0;
        selectionStart = 0;
        selectionEnd = 0;
        selectionAnchor = 0;

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Duration = buffer.Duration;
            viewModel.CurrentPosition = TimeSpan.Zero;
            viewModel.HasAudio = true;
            viewModel.StatusMessage = "Demo audio loaded";
        }

        WaveformCanvas.InvalidateVisual();
    }

    // Render waveform

    private void WaveformCanvas_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        if (renderer == null)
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
            cursorPosition,
            selectionStart,
            selectionEnd);

        canvas.Restore();
    }

    // Begin selection

    private void WaveformCanvas_MouseLeftButtonDown(
        object sender, MouseButtonEventArgs e)
    {
        if (audio == null)
            return;

        Point position = e.GetPosition(WaveformCanvas);

        if (position.X < WaveformRenderer.LabelWidth)
            return;

        Focus();

        selectionAnchor = GetTimeFromPosition(position.X);

        selectionStart = selectionAnchor;
        selectionEnd = selectionAnchor;
        cursorPosition = selectionAnchor;

        isSelecting = WaveformCanvas.CaptureMouse();

        UpdateViewModel();

        WaveformCanvas.InvalidateVisual();

        e.Handled = true;
    }

    // Update selection while dragging

    private void WaveformCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!isSelecting || audio == null)
            return;

        Point position = e.GetPosition(WaveformCanvas);

        double time = GetTimeFromPosition(position.X);

        selectionStart = Math.Min(selectionAnchor, time);
        selectionEnd = Math.Max(selectionAnchor, time);

        cursorPosition = time;

        UpdateViewModel();

        WaveformCanvas.InvalidateVisual();
    }

    // Finish selection

    private void WaveformCanvas_MouseLeftButtonUp(
        object sender, MouseButtonEventArgs e)
    {
        if (!isSelecting)
            return;

        double time = GetTimeFromPosition(e.GetPosition(WaveformCanvas).X);

        selectionStart = Math.Min(selectionAnchor, time);
        selectionEnd = Math.Max(selectionAnchor, time);

        isSelecting = false;

        WaveformCanvas.ReleaseMouseCapture();

        cursorPosition = selectionStart;

        UpdateViewModel();

        WaveformCanvas.InvalidateVisual();

        e.Handled = true;
    }

    private void WaveformCanvas_LostMouseCapture(
        object sender, MouseEventArgs e)
    {
        isSelecting = false;
    }

    // Convert horizontal mouse position to audio time

    private double GetTimeFromPosition(double x)
    {
        if (audio == null)
            return 0;

        double width = WaveformCanvas.ActualWidth - WaveformRenderer.LabelWidth;

        if (width <= 0)
            return 0;

        double ratio = (x - WaveformRenderer.LabelWidth) / width;

        ratio = Math.Clamp(ratio, 0, 1);

        return ratio * audio.DurationSeconds;
    }

    // Update application state

    private void UpdateViewModel()
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        viewModel.CurrentPosition = TimeSpan.FromSeconds(cursorPosition);
        viewModel.SelectionStart = TimeSpan.FromSeconds(selectionStart);
        viewModel.SelectionEnd = TimeSpan.FromSeconds(selectionEnd);
    }
}