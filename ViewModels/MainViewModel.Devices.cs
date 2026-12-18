using System.Text;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly AudioHostService audioHostService = new();

    private readonly AudioDeviceService audioDeviceService = new();

    // Inspect available audio devices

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
                var inputs = audioDeviceService.GetRecordingDevices(
                    host.Type);

                var outputs = audioDeviceService.GetPlaybackDevices(
                    host.Type);

                // Recording inputs

                report.AppendLine();
                report.AppendLine("RECORDING INPUTS");

                var recordingInputs = inputs
                    .Where(device => device.IsInput)
                    .ToList();

                if (recordingInputs.Count == 0)
                    report.AppendLine("  No active inputs found.");

                foreach (var device in recordingInputs)
                {
                    string marker = device.IsDefault
                        ? " [Default]"
                        : string.Empty;

                    report.AppendLine($"  {device.DisplayName}{marker}");
                }

                // Loopback inputs

                if (host.SupportsLoopback)
                {
                    report.AppendLine();
                    report.AppendLine("SYSTEM AUDIO / LOOPBACK");

                    var loopbackInputs = inputs
                        .Where(device => device.IsLoopback)
                        .ToList();

                    if (loopbackInputs.Count == 0)
                        report.AppendLine("  No loopback sources found.");

                    foreach (var device in loopbackInputs)
                    {
                        string marker = device.IsDefault
                            ? " [Default Output]"
                            : string.Empty;

                        report.AppendLine($"  {device.DisplayName}{marker}");
                    }
                }

                // Playback outputs

                report.AppendLine();
                report.AppendLine("PLAYBACK OUTPUTS");

                if (outputs.Count == 0)
                    report.AppendLine("  No active outputs found.");

                foreach (var device in outputs)
                {
                    string marker = device.IsDefault
                        ? " [Default]"
                        : string.Empty;

                    report.AppendLine($"  {device.DisplayName}{marker}");
                }
            }
            catch (Exception ex)
            {
                report.AppendLine($"  Device detection failed: {ex.Message}");
            }

            report.AppendLine();
            report.AppendLine();
        }

        string result = report.ToString();

        System.Diagnostics.Debug.WriteLine(result);

        MessageBox.Show(
            Application.Current.MainWindow,
            result,
            "Catbird - Audio Device Report",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}