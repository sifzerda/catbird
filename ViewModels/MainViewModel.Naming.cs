using System.IO;
using System.Windows;
using Catbird.Services;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private static string NamingPath => Path.Combine(new SettingsService().SettingsDirectory, "recording-name.txt");

    private string PreviewRecordingName(string template) => RecordingNames.Create(template, DateTime.Now,
        SelectedRecordingDevice?.DisplayName ?? "Input", SelectedRecordingDevice?.Host.ToString() ?? "Wasapi",
        SelectedRecordingFormat?.SampleRate ?? 48000, SelectedRecordingFormat?.Channels ?? 2,
        Sessions.Concat(ClosedSessions).Select(s => s.Name));

    private string NextRecordingName()
    {
        try { return PreviewRecordingName(RecordingNames.Load(NamingPath)); }
        catch (FormatException) { return PreviewRecordingName(RecordingNames.Default); }
    }

    [RelayCommand]
    private void ConfigureRecordingNames()
    {
        var window = new RecordingNameWindow(NamingPath, PreviewRecordingName) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }
}
