using System.IO;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    [RelayCommand]
    private void OpenPreferences()
    {
        if (IsSessionBusy)
        {
            StatusMessage = "Finish the current operation or stop the transport before opening preferences.";
            return;
        }
        var window = new PreferencesWindow(this, PreviewRecordingName) { Owner = Application.Current.MainWindow };
        if (window.ShowDialog() == true) StatusMessage = "Preferences saved";
    }

    internal string DefaultRecordingFolder => sessionStorage.Folders.Default;

    internal void SaveWithRecordingFolder(string? folder, Action commit)
    {
        if (IsSessionBusy) throw new InvalidOperationException("Stop the transport before changing storage.");
        if (folder == null) { commit(); return; }
        sessionStorage.Folders.Apply(folder, commit);
        OnPropertyChanged(nameof(SessionStorageDirectory));
    }

    internal void CommitPreferences(AudioHostInfo host, double volume, bool loop, string pattern, ExportPreferences exports)
    {
        if (IsSessionBusy) throw new InvalidOperationException("Stop the transport before saving preferences.");
        var oldHost = SelectedAudioHost;
        var oldVolume = Volume;
        var oldLoop = IsLoopEnabled;
        string exportPath = Path.Combine(settingsService.SettingsDirectory, "export.json");
        try
        {
            PreferenceCommit.Save(NamingPath, () => RecordingNames.Save(NamingPath, pattern),
                exportPath, () => exports.Save(exportPath), () =>
                {
                    SelectedAudioHost = host;
                    Volume = volume;
                    IsLoopEnabled = loop;
                    SaveSettings();
                });
        }
        catch
        {
            SelectedAudioHost = oldHost;
            Volume = oldVolume;
            IsLoopEnabled = oldLoop;
            throw;
        }
    }
}
