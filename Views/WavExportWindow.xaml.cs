using System.IO;
using System.Windows;
using System.Windows.Input;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;
using Microsoft.Win32;

namespace Catbird.Views;

public partial class WavExportWindow : Window
{
    private readonly RecordingSession recording;
    private readonly AudioTimeline timeline;
    private readonly string suggestedName;
    private CancellationTokenSource? operation;
    public string Summary { get; private set; } = "";

    private bool IsMp3 => FileType.SelectedIndex == 1;
    private int Kbps => Bitrate.SelectedItem is int value ? value : 320;
    private WavEncoding EncodingChoice => Pcm16.IsChecked == true ? WavEncoding.Pcm16 :
        Float32.IsChecked == true ? WavEncoding.Float32 : WavEncoding.Pcm24;

    public WavExportWindow(RecordingSession recording, AudioTimeline timeline, bool selection)
    {
        InitializeComponent();
        this.recording = recording;
        this.timeline = timeline;
        var name = recording.Name;
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        suggestedName = name.Trim().TrimEnd('.') + (selection ? " - Selection" : "") + ".wav";
        Scope.Text = (selection ? "Selection only" : "Entire edited recording") + "   /   " + timeline.Duration.ToString("c");
        FormatText.Text = $"{timeline.SampleRate:N0} Hz   /   {(timeline.Channels == 2 ? "Stereo" : "Mono")}   /   {timeline.TotalFrames:N0} frames";
        Bitrate.ItemsSource = Mp3ExportService.Bitrates;
        Bitrate.SelectedItem = 320;
        Bitrate.SelectionChanged += (_, _) => RefreshSize();
        FileType.SelectionChanged += (_, _) => RefreshSize();
        Pcm16.Checked += (_, _) => RefreshSize();
        Pcm24.Checked += (_, _) => RefreshSize();
        Float32.Checked += (_, _) => RefreshSize();
        Closing += (_, e) =>
        {
            if (operation == null) return;
            e.Cancel = true;
            RequestCancel();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            RequestCancel();
        };
        RefreshSize();
    }

    private void RefreshSize()
    {
        WaveOptions.Visibility = IsMp3 ? Visibility.Collapsed : Visibility.Visible;
        Mp3Options.Visibility = IsMp3 ? Visibility.Visible : Visibility.Collapsed;
        Feedback.Text = "";
        if (IsMp3)
        {
            int rate = Mp3ExportService.OutputRate(timeline.SampleRate);
            long estimate = Mp3ExportService.EstimateBytes(timeline.Duration, Kbps);
            SizeText.Text = $"MP3   /   {rate:N0} Hz   /   approximately {estimate / 1048576.0:N2} MiB";
            Hint.Text = Mp3ExportService.FindEncoder() == null
                ? "MP3 requires FFmpeg. Install Gyan.FFmpeg with WinGet and restart Catbird."
                : "Constant bitrate. Normalise loud audio before export to reduce clipping.";
            return;
        }
        var layout = WavExportService.Describe(timeline.TotalFrames, timeline.Channels, EncodingChoice);
        SizeText.Text = $"{(layout.Rf64 ? "RF64" : "WAV")}   /   {layout.FileBytes / 1048576.0:N2} MiB";
        Hint.Text = (layout.Rf64 ? "Large file. Your player must support RF64. " : "") +
            (EncodingChoice == WavEncoding.Float32 ? "Preserves levels above full scale for further editing."
            : "Samples above full scale will be clipped. Normalise first if needed.");
    }

    private void RequestCancel()
    {
        if (operation == null) { Close(); return; }
        operation.Cancel();
        CancelButton.IsEnabled = false;
        Feedback.Text = "Cancelling export...";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => RequestCancel();

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        bool mp3 = IsMp3;
        string extension = mp3 ? ".mp3" : ".wav";
        var picker = new SaveFileDialog
        {
            Title = mp3 ? "Export MP3" : "Export WAV",
            Filter = mp3 ? "MP3 audio (*.mp3)|*.mp3" : "Wave audio (*.wav)|*.wav", DefaultExt = extension,
            FileName = Path.ChangeExtension(suggestedName, extension), AddExtension = true, OverwritePrompt = true
        };
        if (picker.ShowDialog(this) != true) return;
        using var active = new CancellationTokenSource();
        operation = active;
        FileType.IsEnabled = Mp3Options.IsEnabled = Options.IsEnabled = ExportButton.IsEnabled = false;
        Bar.Visibility = Visibility.Visible;
        Bar.Value = 0;
        Feedback.Text = "Exporting...";
        var format = EncodingChoice;
        var progress = new Progress<int>(percent =>
        {
            if (operation != active || active.IsCancellationRequested) return;
            Bar.Value = percent;
            Feedback.Text = $"Exporting {percent}%";
        });
        bool success = false;
        try
        {
            bool overwrite = File.Exists(picker.FileName);
            long over = mp3
                ? await Mp3ExportService.ExportAsync(recording, timeline, Kbps, picker.FileName,
                    overwrite, progress, active.Token)
                : (await WavExportService.ExportAsync(recording, timeline, format, picker.FileName,
                    overwrite, progress, active.Token)).OverRange;
            Summary = $"Exported {Path.GetFileName(picker.FileName)}";
            if (over > 0 && (mp3 || format != WavEncoding.Float32))
            {
                Summary += $" ({over:N0} samples clipped)";
                MessageBox.Show(this, Summary + ". Normalise or export as float to avoid clipping.",
                    "Catbird - Audio export", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            success = true;
        }
        catch (OperationCanceledException) { Feedback.Text = "Export cancelled."; }
        catch (Exception ex) { Feedback.Text = $"Export failed. {ex.Message}"; }
        finally
        {
            operation = null;
            Bar.Visibility = Visibility.Collapsed;
            FileType.IsEnabled = Mp3Options.IsEnabled = Options.IsEnabled = ExportButton.IsEnabled = CancelButton.IsEnabled = true;
        }
        if (success) DialogResult = true;
    }
}
