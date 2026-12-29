using System.Windows;
using Catbird.Models;
using Catbird.Services;

namespace Catbird.Views;

public partial class SessionSpaceWindow : Window
{
    private readonly string[] roots;
    private readonly RecordingSession[] sessions;
    private SessionSpace? report;
    private bool busy;

    public SessionSpaceWindow(string[] roots, RecordingSession[] sessions)
    {
        InitializeComponent();
        this.roots = roots;
        this.sessions = sessions;
        Loaded += Refresh_Click;
        Closing += (_, e) => e.Cancel = busy;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await UpdateAsync(false);

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        if (busy || report == null || report.FileCount == 0) return;
        if (CatbirdDialog.ShowMessage(this,
            $"Permanently remove {report.FileCount} waveform files ({SessionSpace.Size(report.Removable)}) across the listed folders?\n\nRecordings, pasted audio, edits and backups will be kept.",
            "Catbird - Clear Waveform Caches", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes) await UpdateAsync(true);
    }

    private async Task UpdateAsync(bool clean)
    {
        if (busy) return;
        busy = true;
        RefreshButton.IsEnabled = CleanButton.IsEnabled = CloseButton.IsEnabled = false;
        Notice.Text = clean ? "Clearing waveform caches..." : "Checking recording folders...";
        try
        {
            string prefix = "";
            if (clean && report is { } snapshot)
            {
                var result = await Task.Run(snapshot.Clean);
                prefix = $"Removed {result.Removed} files ({SessionSpace.Size(result.Bytes)}). Skipped {result.Skipped}. ";
            }
            report = await Task.Run(() => SessionSpace.Scan(roots, sessions));
            Folders.ItemsSource = report.Locations;
            Notice.Text = prefix + $"{SessionSpace.Size(report.Removable)} removable across {report.FileCount} files.";
            CleanButton.IsEnabled = report.FileCount > 0;
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally
        {
            busy = false;
            RefreshButton.IsEnabled = CloseButton.IsEnabled = true;
        }
    }
}
