using System.ComponentModel;
using System.IO;
using System.Windows;
using Catbird.ViewModels;

namespace Catbird;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;

    public MainWindow()
    {
        InitializeComponent();
        var area = SystemParameters.WorkArea;
        Width = LayoutRules.InitialExtent(Width, area.Width, MinWidth);
        Height = LayoutRules.InitialExtent(Height, area.Height, MinHeight);
        LayoutRoot.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double width = e.NewSize.Width;
            FitBar(AdaptiveMenuBar, width, 950);
            FitBar(AdaptiveTransportToolbar, width, 1100);
            FitBar(AdaptiveEditingToolbar, width, 1090);
            FitBar(AdaptiveSelectionPanel, width, 1020);
            FitBar(AdaptiveAudioStatusBar, width, 1010);
        };

        viewModel = new MainViewModel();

        DataContext = viewModel;

        AllowDrop = true;
        PreviewDragOver += PreviewAudioDrag;
        PreviewDragEnter += PreviewAudioDrag;
        PreviewDrop += DropAudio;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private static void FitBar(FrameworkElement bar, double width, double target)
    {
        double scale = LayoutRules.Scale(width, target);
        if (bar.LayoutTransform.Value.M11 == scale) return;
        bar.LayoutTransform = scale == 1 ? System.Windows.Media.Transform.Identity :
            new System.Windows.Media.ScaleTransform(scale, scale);
    }

    private bool CanImportDrop(DragEventArgs e, out string[] files)
    {
        files = e.Data.GetData(DataFormats.FileDrop) as string[] ?? [];
        return (e.AllowedEffects & DragDropEffects.Copy) != 0 &&
            viewModel.AcceptsAudioDrop && files.Any(Services.Audio.AudioImportBatch.Supports);
    }

    private void PreviewAudioDrag(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = CanImportDrop(e, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropAudio(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (!CanImportDrop(e, out var files)) return;
        e.Effects = DragDropEffects.Copy;
        viewModel.ImportAudioCommand.Execute(files);
    }

    // Application startup and recording recovery

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Report sessions restored from backup metadata

        if (viewModel.MetadataRecoveryMessages.Count > 0)
        {
            var messages = viewModel.MetadataRecoveryMessages;
            string details = string.Join(Environment.NewLine, messages.Take(10));

            if (messages.Count > 10)
            {
                details += Environment.NewLine + $"And {messages.Count - 10} additional recordings.";
            }

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                $"Catbird restored metadata for {messages.Count} recording(s).\n\n" +
                $"{details}\n\n" +
                "Please review the recovered recordings.",
                "Catbird - Metadata Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        if (!string.IsNullOrWhiteSpace(viewModel.SettingsWarning))
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                viewModel.SettingsWarning,
                "Catbird - Audio Preferences",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        if (viewModel.RecoveryResults.Count > 0)
        {
            var results = viewModel.RecoveryResults;

            int recovered = results.Count(result => result.Recovered && !result.RequiresAttention);
            int attention = results.Count(result => result.RequiresAttention);

            var details = results.Take(10).Select(result =>
            {
                string duration = result.RecoveredDuration.ToString(@"hh\:mm\:ss");

                return result.Recovered
                    ? $"{result.RecordingName} ({duration})\n{result.Message}"
                    : $"{result.RecordingName}\n{result.Message}";
            });

            string message = $"Recordings recovered: {recovered}\n" + $"Requiring attention: {attention}\n\n" + string.Join("\n\n", details);

            if (results.Count > 10)
                message += $"\n\n{results.Count - 10} additional recordings.";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                message,
                "Catbird - Recording Recovery",
                MessageBoxButton.OK,
                attention > 0
                    ? MessageBoxImage.Warning
                    : MessageBoxImage.Information);
        }

        if (viewModel.SessionLoadErrors.Count == 0)
            return;

        string errors = string.Join(Environment.NewLine, viewModel.SessionLoadErrors);

        global::Catbird.Views.CatbirdDialog.ShowMessage(
            this,
            $"Some recording sessions require attention.\n\n{errors}",
            "Catbird - Session Recovery",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    // Application shutdown

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        // Prevent closing during project operations

        if (viewModel.IsProjectBusy)
        {
            e.Cancel = true;

            global::Catbird.Views.CatbirdDialog.ShowMessage(this, "Please wait for the current project operation to finish.", "Catbird", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        // Prevent closing during recording

        if (viewModel.IsRecording)
        {
            e.Cancel = true;

            global::Catbird.Views.CatbirdDialog.ShowMessage(this, "Please stop recording before closing Catbird.", "Catbird", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        // Prevent closing during test generation

        if (viewModel.IsGeneratingTestAudio)
        {
            e.Cancel = true;

            global::Catbird.Views.CatbirdDialog.ShowMessage(this, "Please wait for the test recording to finish.", "Catbird", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        // Preserve all unfinished recording sessions

        try
        {
            viewModel.SaveSessions();
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            e.Cancel = true;

            global::Catbird.Views.CatbirdDialog.ShowMessage(this, $"Catbird could not preserve your sessions.\n\n{ex.Message}", "Unable to Save Sessions", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Final cleanup, runs only once the window has actually closed

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        viewModel.DisposeEditing();
        viewModel.DisposePlayback();
        viewModel.DisposeDeviceMonitoring();

        try
        {
            viewModel.SaveSettings();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage($"Unable to save audio preferences.\n\n{ex.Message}", "Catbird - Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

}
