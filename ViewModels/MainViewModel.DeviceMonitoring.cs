// ViewModels/MainViewModel.DeviceMonitoring.cs

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private AudioDeviceMonitor? audioDeviceMonitor;

    private DispatcherTimer? deviceRefreshTimer;

    private Dispatcher? deviceMonitorDispatcher;

    private bool deviceRefreshPending;

    private bool isCheckingRecordingDevice;

    private bool deviceCheckPending;

    // Initialise automatic device monitoring

    private void InitialiseDeviceMonitoring()
    {
        if (audioDeviceMonitor != null)
            return;

        deviceMonitorDispatcher = Application.Current.Dispatcher;

        deviceRefreshTimer = new DispatcherTimer(
            DispatcherPriority.Background,
            deviceMonitorDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };

        deviceRefreshTimer.Tick += DeviceRefreshTimer_Tick;

        try
        {
            audioDeviceMonitor = new AudioDeviceMonitor();

            audioDeviceMonitor.DevicesChanged +=
                AudioDeviceMonitor_DevicesChanged;
        }
        catch (COMException ex)
        {
            DisposeDeviceMonitoring();

            Debug.WriteLine(
                $"Audio device monitoring unavailable: {ex.Message}");
        }
    }

    // Marshal Windows notifications onto the UI thread

    private void AudioDeviceMonitor_DevicesChanged(
        object? sender, EventArgs e)
    {
        var dispatcher = deviceMonitorDispatcher;

        if (dispatcher == null ||
            dispatcher.HasShutdownStarted ||
            dispatcher.HasShutdownFinished)
        {
            return;
        }

        _ = dispatcher.InvokeAsync(() =>
        {
            if (deviceRefreshTimer == null)
                return;

            deviceRefreshPending = true;

            deviceRefreshTimer.Stop();

            deviceRefreshTimer.Start();

        }, DispatcherPriority.Background);
    }

    // Combine repeated Windows device notifications

    private async void DeviceRefreshTimer_Tick(
        object? sender, EventArgs e)
    {
        deviceRefreshTimer?.Stop();

        if (!deviceRefreshPending)
            return;

        // Check the active device without changing user selections

        if (IsRecording)
        {
            await CheckActiveRecordingDeviceAsync();

            return;
        }

        // Defer refreshing while other operations are active

        if (!CanChangeDevices || IsProjectBusy || isRefreshingDevices)
        {
            deviceRefreshTimer?.Start();

            return;
        }

        deviceRefreshPending = false;

        RefreshDevices();
    }

    // Check whether the device being recorded is still available

    private async Task CheckActiveRecordingDeviceAsync()
    {
        if (isCheckingRecordingDevice)
        {
            deviceCheckPending = true;

            return;
        }

        var device = activeRecordingDevice;

        var cancellation = recordingCancellation;

        if (device == null ||
            cancellation == null ||
            cancellation.IsCancellationRequested)
        {
            return;
        }

        isCheckingRecordingDevice = true;

        try
        {
            bool available = await Task.Run(
                () => IsRecordingDeviceAvailable(device));

            if (available)
                return;

            // Allow Windows to complete temporary device changes

            await Task.Delay(500);

            if (!IsCurrentRecording(device, cancellation))
                return;

            available = await Task.Run(
                () => IsRecordingDeviceAvailable(device));

            if (available)
                return;

            if (!IsCurrentRecording(device, cancellation))
                return;

            RequestRecordingStop(
                RecordingStopReason.DeviceUnavailable,
                $"The recording device '{device.Name}' is no longer available.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"Unable to check recording device: {ex.Message}");

            // A failed enumeration does not prove device removal

            if (IsCurrentRecording(device, cancellation))
            {
                DeviceMessage =
                    "Unable to verify recording device availability.";

                deviceCheckPending = true;
            }
        }
        finally
        {
            isCheckingRecordingDevice = false;

            if (deviceCheckPending)
            {
                deviceCheckPending = false;

                deviceRefreshPending = true;

                deviceRefreshTimer?.Start();
            }
        }
    }

    // Ensure an older device check cannot stop a newer recording

    private bool IsCurrentRecording(
        AudioDeviceInfo device,
        CancellationTokenSource cancellation)
    {
        return IsRecording &&
               ReferenceEquals(activeRecordingDevice, device) &&
               ReferenceEquals(recordingCancellation, cancellation) &&
               !cancellation.IsCancellationRequested;
    }

    // Examine available devices without refreshing dropdowns

    private static bool IsRecordingDeviceAvailable(
        AudioDeviceInfo device)
    {
        var service = new AudioDeviceService();

        var devices = service.GetRecordingDevices(device.Host);

        if (device.Host == AudioHostType.Wasapi)
        {
            return devices.Any(candidate =>
                candidate.DeviceType == device.DeviceType &&
                string.Equals(
                    candidate.Id,
                    device.Id,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (device.Host == AudioHostType.MME)
        {
            // MME device numbers may change after hardware events

            return devices.Any(candidate =>
                candidate.DeviceType == device.DeviceType &&
                string.Equals(
                    candidate.Name,
                    device.Name,
                    StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }

    // Apply deferred device updates after recording has finished

    private void RefreshDevicesAfterRecording()
    {
        if (!deviceRefreshPending)
            return;

        if (deviceRefreshTimer == null)
            return;

        deviceRefreshTimer.Stop();

        deviceRefreshTimer.Start();
    }

    // Release monitoring resources

    public void DisposeDeviceMonitoring()
    {
        deviceRefreshPending = false;

        deviceCheckPending = false;

        if (deviceRefreshTimer != null)
        {
            deviceRefreshTimer.Stop();

            deviceRefreshTimer.Tick -= DeviceRefreshTimer_Tick;

            deviceRefreshTimer = null;
        }

        if (audioDeviceMonitor != null)
        {
            audioDeviceMonitor.DevicesChanged -=
                AudioDeviceMonitor_DevicesChanged;

            try
            {
                audioDeviceMonitor.Dispose();
            }
            catch (COMException ex)
            {
                Debug.WriteLine(
                    $"Audio device monitoring cleanup failed: {ex.Message}");
            }
            finally
            {
                audioDeviceMonitor = null;
            }
        }

        deviceMonitorDispatcher = null;
    }
}