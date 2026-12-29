// ViewModels/MainViewModel.Settings.cs

using System.IO;
using System.Windows;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Services;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly SettingsService settingsService = new();

    private ApplicationSettings settings = new();

    private readonly Dictionary<AudioHostType, RecordingFormat>
        formatPreferences = new();

    public string? SettingsWarning => settingsService.LoadWarning;

    // Load settings before device enumeration

    private void LoadSettings()
    {
        settings = settingsService.Load();

        Volume = settings.PlaybackVolume;
        IsLoopEnabled = settings.LoopPlayback;

        recordingPreferences.Clear();
        playbackPreferences.Clear();
        formatPreferences.Clear();

        foreach (var entry in settings.AudioPreferences)
        {
            var host = entry.Key;
            var preferences = entry.Value;

            if (preferences == null)
                continue;

            if (preferences.RecordingDevice != null)
                recordingPreferences[host] = preferences.RecordingDevice;

            if (preferences.PlaybackDevice != null)
                playbackPreferences[host] = preferences.PlaybackDevice;

            if (preferences.RecordingFormat != null)
                formatPreferences[host] = preferences.RecordingFormat;
        }
    }

    // Save current application settings

    public void SaveSettings()
    {
        if (SelectedAudioHost != null)
            settings.SelectedAudioHost = SelectedAudioHost.Type;

        settings.PlaybackVolume = Volume;
        settings.LoopPlayback = IsLoopEnabled;

        foreach (var host in audioHostService.GetAvailableHosts())
        {
            recordingPreferences.TryGetValue(
                host.Type, out var recordingDevice);

            playbackPreferences.TryGetValue(
                host.Type, out var playbackDevice);

            formatPreferences.TryGetValue(
                host.Type, out var recordingFormat);

            settings.AudioPreferences[host.Type] = new AudioHostPreferences
            {
                RecordingDevice = recordingDevice,
                PlaybackDevice = playbackDevice,
                RecordingFormat = recordingFormat
            };
        }

        settingsService.Save(settings);
    }

    // Reset audio configuration

    [RelayCommand]
    private void ResetAudioPreferences()
    {
        if (!CanChangeDevices)
            return;

        var result = global::Catbird.Views.CatbirdDialog.ShowMessage(
            Application.Current.MainWindow,
            "Reset audio devices, recording formats and playback volume?\n\n" +
            "Your recordings and saved projects will be preserved.",
            "Catbird - Reset Audio Preferences",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (result != MessageBoxResult.Yes)
            return;

        recordingPreferences.Clear();
        playbackPreferences.Clear();
        formatPreferences.Clear();

        settings.AudioPreferences.Clear();

        settings.SelectedAudioHost = AudioHostType.Wasapi;

        Volume = 1.0;

        var defaultHost = AudioHosts.FirstOrDefault(
            host => host.Type == AudioHostType.Wasapi)
            ?? AudioHosts.FirstOrDefault();

        if (SelectedAudioHost == defaultHost)
            LoadAudioDevices();
        else
            SelectedAudioHost = defaultHost;

        try
        {
            SaveSettings();

            StatusMessage = "Audio preferences reset";
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                ex.Message,
                "Unable to Save Preferences",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}