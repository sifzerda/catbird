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
    private readonly string preferencesPath = Path.Combine(new Catbird.Services.SettingsService().SettingsDirectory, "export.json");
    private ExportPreferences preferences;
    private int currentFormat = -1;
    private bool switching;

    private readonly RecordingSession recording;
    private readonly AudioTimeline timeline;
    private readonly string suggestedName;
    private CancellationTokenSource? operation;
    public string Summary { get; private set; } = "";

    private CompressedFormat? Extra =>
        FileType.SelectedItem is FrameworkElement { Tag: string tag } &&
        Enum.TryParse<CompressedFormat>(tag, out var value) ? value : null;

    private bool IsFlac => FileType.SelectedIndex == 2;
    private int CompressionLevel => Compression.SelectedIndex switch { 0 => 0, 2 => 8, _ => 5 };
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
        MaxHeight = SystemParameters.WorkArea.Height * 0.93;
        preferences = ExportPreferences.Load(preferencesPath);
        FileType.SelectedIndex = preferences.Format;
        ApplyFormat();
        FileType.SelectionChanged += (_, _) =>
        {
            if (switching) return;
            RememberFormat();
            ApplyFormat();
        };
        Bitrate.SelectionChanged += (_, _) => { if (!switching) RefreshSize(); };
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

    private void RememberFormat()
    {
        if (currentFormat == 0) preferences.WavBits = (int)EncodingChoice;
        else if (currentFormat == 2)
        {
            preferences.FlacBits = (int)EncodingChoice;
            preferences.CompressionIndex = Compression.SelectedIndex;
        }
        else if (currentFormat >= 0)
            preferences.Rates[$"{currentFormat}/{timeline.Channels}"] = Kbps;
    }

    private void ApplyFormat()
    {
        switching = true;
        currentFormat = FileType.SelectedIndex;
        if (IsMp3 || Extra.HasValue)
        {
            var choices = Extra is { } codec
                ? CompressedExportService.Bitrates(codec, timeline.Channels) : Mp3ExportService.Bitrates;
            int fallback = Extra is { } type
                ? CompressedExportService.DefaultBitrate(type, timeline.Channels) : 320;
            Bitrate.ItemsSource = choices;
            Bitrate.SelectedItem = preferences.Rate(currentFormat, timeline.Channels, choices, fallback);
        }
        else
        {
            int bits = IsFlac ? preferences.FlacBits : preferences.WavBits;
            var choice = bits == 16 ? Pcm16 : bits == 32 ? Float32 : Pcm24;
            choice.IsChecked = true;
            Compression.SelectedIndex = preferences.CompressionIndex;
        }
        switching = false;
        RefreshSize();
    }

    private void Defaults_Click(object sender, RoutedEventArgs e)
    {
        preferences = new();
        switching = true;
        FileType.SelectedIndex = 0;
        ApplyFormat();
    }

    private void RefreshSize()
    {
        if (switching) return;
        bool usesBitrate = IsMp3 || Extra.HasValue;
        WaveOptions.Visibility = usesBitrate ? Visibility.Collapsed : Visibility.Visible;
        Mp3Options.Visibility = usesBitrate ? Visibility.Visible : Visibility.Collapsed;
        Feedback.Text = "";
        FlacOptions.Visibility = IsFlac ? Visibility.Visible : Visibility.Collapsed;
        Float32.Visibility = IsFlac ? Visibility.Collapsed : Visibility.Visible;
        if (Extra is { } codec)
        {
            int rate = CompressedExportService.OutputRate(timeline.SampleRate);
            double mib = timeline.Duration.TotalSeconds * Kbps * 125.0 / 1048576;
            SizeText.Text = $"{codec.ToString().ToUpperInvariant()}   /   {rate:N0} Hz   /   approximately {mib:N2} MiB";
            Hint.Text = Mp3ExportService.FindEncoder() == null
                ? "This format requires FFmpeg. Install FFmpeg and restart Catbird."
                : codec switch
                {
                    CompressedFormat.Aac => "AAC in an ADTS stream. Choose M4A for a container with timing information.",
                    CompressedFormat.M4a => "AAC audio in an M4A file. The selected bitrate is a target.",
                    _ => "Windows Media Audio 2. Short clips may include encoder padding."
                };
            return;
        }
        if (IsFlac)
        {
            if (Float32.IsChecked == true) Pcm24.IsChecked = true;
            double raw = (double)timeline.TotalFrames * timeline.Channels * ((int)EncodingChoice / 8);
            SizeText.Text = $"FLAC   /   {raw / 1048576.0:N2} MiB before compression";
            Hint.Text = Mp3ExportService.FindEncoder() == null
                ? "FLAC requires FFmpeg. Install FFmpeg and restart Catbird."
                : "All levels preserve the chosen PCM samples. File size depends on the audio. Over-range samples clip.";
            return;
        }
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
        bool flac = IsFlac;
        var extra = Extra;
        string extension = extra.HasValue ? CompressedExportService.Extension(extra.Value)
            : flac ? ".flac" : mp3 ? ".mp3" : ".wav";
        string label = extension[1..].ToUpperInvariant();
        var picker = new SaveFileDialog
        {
            Title = $"Export {label}",
            Filter = $"{label} audio (*{extension})|*{extension}", DefaultExt = extension,
            FileName = Path.ChangeExtension(suggestedName, extension), AddExtension = true, OverwritePrompt = true
        };
        if (Directory.Exists(preferences.Folder)) picker.InitialDirectory = preferences.Folder;
        if (picker.ShowDialog(this) != true) return;
        using var active = new CancellationTokenSource();
        operation = active;
        Defaults.IsEnabled = FileType.IsEnabled = FlacOptions.IsEnabled = Mp3Options.IsEnabled = Options.IsEnabled = ExportButton.IsEnabled = false;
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
            long over = extra.HasValue
                ? await CompressedExportService.ExportAsync(recording, timeline, extra.Value, Kbps,
                    picker.FileName, overwrite, progress, active.Token)
                : flac
                ? await FlacExportService.ExportAsync(recording, timeline, format, CompressionLevel,
                    picker.FileName, overwrite, progress, active.Token)
                : mp3
                ? await Mp3ExportService.ExportAsync(recording, timeline, Kbps, picker.FileName,
                    overwrite, progress, active.Token)
                : (await WavExportService.ExportAsync(recording, timeline, format, picker.FileName,
                    overwrite, progress, active.Token)).OverRange;
            Summary = $"Exported {Path.GetFileName(picker.FileName)}";
            if (over > 0 && (extra.HasValue || mp3 || format != WavEncoding.Float32))
            {
                Summary += $" ({over:N0} samples clipped)";
                global::Catbird.Views.CatbirdDialog.ShowMessage(this, Summary + ". Normalise or export as float to avoid clipping.",
                    "Catbird - Audio export", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            success = true;
            try
            {
                RememberFormat();
                preferences.Format = currentFormat;
                preferences.Folder = Path.GetDirectoryName(picker.FileName) ?? "";
                preferences.Save(preferencesPath);
            }
            catch (Exception ex)
            {
                Summary += " (export preferences could not be saved)";
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
        catch (OperationCanceledException) { Feedback.Text = "Export cancelled."; }
        catch (Exception ex)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.Export, ex);
            Feedback.Text = $"Export failed. {ex.Message}";
        }
        finally
        {
            operation = null;
            Bar.Visibility = Visibility.Collapsed;
            Defaults.IsEnabled = FileType.IsEnabled = FlacOptions.IsEnabled = Mp3Options.IsEnabled = Options.IsEnabled = ExportButton.IsEnabled = CancelButton.IsEnabled = true;
        }
        if (success) DialogResult = true;
    }
}
