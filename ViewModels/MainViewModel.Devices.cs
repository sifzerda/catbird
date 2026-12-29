// ViewModels/MainViewModel.Devices.cs

using System.Text;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly AudioHostService audioHostService = new();

    private readonly AudioDeviceService audioDeviceService = new();

    // Remember selections independently for each host

    private readonly Dictionary<AudioHostType, AudioDeviceInfo> recordingPreferences = new();

    private readonly Dictionary<AudioHostType, AudioDeviceInfo> playbackPreferences = new();

    private bool isRefreshingDevices;

    // Available audio hosts

    [ObservableProperty]
    private IReadOnlyList<AudioHostInfo> audioHosts =
        Array.Empty<AudioHostInfo>();

    // Available devices

    [ObservableProperty]
    private IReadOnlyList<AudioDeviceInfo> recordingDevices =
        Array.Empty<AudioDeviceInfo>();

    [ObservableProperty]
    private IReadOnlyList<AudioDeviceInfo> playbackDevices =
        Array.Empty<AudioDeviceInfo>();

    // Selected audio host

    [ObservableProperty]
    private AudioHostInfo? selectedAudioHost;

    // Selected recording device

    [ObservableProperty]
    private AudioDeviceInfo? selectedRecordingDevice;

    // Selected playback device

    [ObservableProperty]
    private AudioDeviceInfo? selectedPlaybackDevice;

    // Device notifications

    [ObservableProperty]
    private string deviceMessage = string.Empty;

    public bool CanChangeDevices =>
        !IsRecording && !IsPlaying && !IsGeneratingTestAudio;

    // Initialise audio devices

    private void InitialiseAudioDevices()
    {
        AudioHosts = audioHostService.GetAvailableHosts();

        SelectedAudioHost = AudioHosts.FirstOrDefault(
            host => host.Type == settings.SelectedAudioHost);

        SelectedAudioHost ??= AudioHosts.FirstOrDefault(
            host => host.Type == AudioHostType.Wasapi);

        SelectedAudioHost ??= AudioHosts.FirstOrDefault();
    }

    // Respond to audio host changes

    partial void OnSelectedAudioHostChanged(AudioHostInfo? value)
    {
        if (value == null || isRefreshingDevices)
            return;

        LoadAudioDevices();
    }

    // Remember recording device

    partial void OnSelectedRecordingDeviceChanged(AudioDeviceInfo? value)
    {
        if (isRefreshingDevices)
            return;

        if (value != null)
            recordingPreferences[value.Host] = value;

        UpdateDeviceMessage();

        LoadRecordingFormats();
    }

    // Remember playback device

    partial void OnSelectedPlaybackDeviceChanged(AudioDeviceInfo? value)
    {
        if (isRefreshingDevices || value == null)
            return;

        playbackPreferences[SelectedAudioHost?.Type ?? value.Host] = value;

        UpdateDeviceMessage();
    }

    // Refresh audio devices

    [RelayCommand]
    private void RefreshDevices()
    {
        if (!CanChangeDevices)
            return;

        LoadAudioDevices();
    }

    // Discover recording and playback devices

    private void LoadAudioDevices()
    {
        if (SelectedAudioHost == null || isRefreshingDevices)
            return;

        isRefreshingDevices = true;

        try
        {
            var host = SelectedAudioHost.Type;

            recordingPreferences.TryGetValue(
                host, out var previousRecording);

            playbackPreferences.TryGetValue(
                host, out var previousPlayback);

            var inputs = audioDeviceService.GetRecordingDevices(host);

            var outputs = audioDeviceService.GetPlaybackDevices(host);

            RecordingDevices = inputs
                .OrderByDescending(device => device.IsLoopback)
                .ThenByDescending(device => device.IsDefault)
                .ThenBy(device => device.Name)
                .ToArray();

            PlaybackDevices = outputs
                .OrderByDescending(device => device.IsDefault)
                .ThenBy(device => device.Name)
                .ToArray();

            // Restore the previous recording device

            if (previousRecording != null)
            {
                SelectedRecordingDevice = FindDevice(
                    RecordingDevices, previousRecording);
            }
            else
            {
                SelectedRecordingDevice =
                    GetPreferredRecordingDevice(RecordingDevices);
            }

            // Restore the previous playback device

            if (previousPlayback != null)
            {
                SelectedPlaybackDevice = FindDevice(
                    PlaybackDevices, previousPlayback);
            }
            else
            {
                SelectedPlaybackDevice = PlaybackDevices
                    .FirstOrDefault(device => device.IsDefault)
                    ?? PlaybackDevices.FirstOrDefault();
            }

            // Remember successful selections

            if (SelectedRecordingDevice != null)
                recordingPreferences[host] = SelectedRecordingDevice;

            if (SelectedPlaybackDevice != null)
                playbackPreferences[host] = SelectedPlaybackDevice;

            UpdateDeviceMessage();
        }
        catch (Exception ex)
        {
            RecordingDevices = Array.Empty<AudioDeviceInfo>();
            PlaybackDevices = Array.Empty<AudioDeviceInfo>();

            SelectedRecordingDevice = null;
            SelectedPlaybackDevice = null;

            DeviceMessage = $"Audio device detection failed: {ex.Message}";
        }
        finally
        {
            isRefreshingDevices = false;

            LoadRecordingFormats();
        }
    }

    // Match previously selected devices

    private static AudioDeviceInfo? FindDevice(
        IReadOnlyList<AudioDeviceInfo> devices,
        AudioDeviceInfo previous)
    {
        if (previous.Host == AudioHostType.MME)
        {
            // MME device numbers can change after reconnecting hardware.

            var matches = devices.Where(device =>
                device.Name == previous.Name &&
                device.DeviceType == previous.DeviceType).ToArray();

            return matches.Length == 1 ? matches[0] : null;
        }

        return devices.FirstOrDefault(device =>
            device.Id == previous.Id &&
            device.DeviceType == previous.DeviceType &&
            device.Host == previous.Host);
    }

    // Preferred recording device

    private static AudioDeviceInfo? GetPreferredRecordingDevice(
        IReadOnlyList<AudioDeviceInfo> devices)
    {
        // Default Windows playback loopback

        var defaultLoopback = devices.FirstOrDefault(
            device => device.IsLoopback && device.IsDefault);

        if (defaultLoopback != null)
            return defaultLoopback;

        // Stereo Mix

        var stereoMix = devices.FirstOrDefault(device =>
            device.Name.Contains(
                "Stereo Mix", StringComparison.OrdinalIgnoreCase));

        if (stereoMix != null)
            return stereoMix;

        // Other loopback source

        var loopback = devices.FirstOrDefault(
            device => device.IsLoopback);

        if (loopback != null)
            return loopback;

        // Default microphone or input

        return devices.FirstOrDefault(device => device.IsDefault)
            ?? devices.FirstOrDefault();
    }

    // Device status

    private void UpdateDeviceMessage()
    {
        if (RecordingDevices.Count == 0)
        {
            DeviceMessage = SelectedAudioHost?.Type == AudioHostType.Asio
                ? "No ASIO driver detected. Install your interface driver or select Windows WASAPI."
                : "No recording devices detected.";
            return;
        }

        if (SelectedRecordingDevice == null)
        {
            DeviceMessage =
                "The previous recording device is unavailable. Select another device.";

            return;
        }

        if (PlaybackDevices.Count == 0)
        {
            DeviceMessage = "No playback devices detected.";
            return;
        }

        if (SelectedPlaybackDevice == null)
        {
            DeviceMessage =
                "The previous playback device is unavailable. Select another device.";

            return;
        }

        DeviceMessage = string.Empty;
    }

    // Development audio device report

    [RelayCommand]
    private void InspectAudioDevices()
    {
        var report = new StringBuilder();

        report.AppendLine("CATBIRD AUDIO DEVICE REPORT");
        report.AppendLine();

        foreach (var host in audioHostService.GetAvailableHosts())
        {
            report.AppendLine(host.Name.ToUpperInvariant());

            report.AppendLine(new string('-', 40));

            try
            {
                var inputs = audioDeviceService.GetRecordingDevices(host.Type);

                var outputs = audioDeviceService.GetPlaybackDevices(host.Type);

                report.AppendLine();
                report.AppendLine("RECORDING INPUTS");

                foreach (var device in inputs.Where(device => device.IsInput))
                {
                    string marker = device.IsDefault ? " [Default]" : "";

                    report.AppendLine($"  {device.DisplayName}{marker}");
                }

                if (host.SupportsLoopback)
                {
                    report.AppendLine();
                    report.AppendLine("SYSTEM AUDIO / LOOPBACK");

                    foreach (var device in inputs.Where(device => device.IsLoopback))
                    {
                        string marker = device.IsDefault
                            ? " [Default Output]"
                            : "";

                        report.AppendLine($"  {device.DisplayName}{marker}");
                    }
                }

                report.AppendLine();
                report.AppendLine("PLAYBACK OUTPUTS");

                foreach (var device in outputs)
                {
                    string marker = device.IsDefault ? " [Default]" : "";

                    report.AppendLine($"  {device.DisplayName}{marker}");
                }
            }
            catch (Exception ex)
            {
                report.AppendLine($"Device detection failed: {ex.Message}");
            }

            report.AppendLine();
        }

        global::Catbird.Views.CatbirdDialog.ShowMessage(
            Application.Current.MainWindow,
            report.ToString(),
            "Catbird - Audio Device Report",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    // Inspect supported audio formats

    [RelayCommand]
    private void InspectRecordingFormats()
    {
        if (SelectedRecordingDevice == null)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                "Select a recording device first.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        var report = new StringBuilder();

        report.AppendLine("CATBIRD RECORDING FORMAT REPORT");
        report.AppendLine();

        report.AppendLine($"Host: {SelectedAudioHost?.Name}");

        report.AppendLine($"Device: {SelectedRecordingDevice.DisplayName}");

        report.AppendLine($"Loopback: {SelectedRecordingDevice.IsLoopback}");

        report.AppendLine();

        report.AppendLine("SELECTED FORMAT");
        report.AppendLine();

        report.AppendLine(
            SelectedRecordingFormat?.Description ?? "Unavailable");

        report.AppendLine();

        report.AppendLine("AVAILABLE FORMATS");
        report.AppendLine();

        if (supportedFormats.Count == 0)
        {
            report.AppendLine("No supported formats detected.");

            report.AppendLine(FormatMessage);
        }

        foreach (var format in supportedFormats
            .OrderBy(item => item.Channels)
            .ThenBy(item => item.SampleRate)
            .ThenBy(item => item.BitsPerSample))
        {
            report.AppendLine(format.Description);
        }

        global::Catbird.Views.CatbirdDialog.ShowMessage(
            Application.Current.MainWindow,
            report.ToString(),
            "Catbird - Recording Format Report",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}