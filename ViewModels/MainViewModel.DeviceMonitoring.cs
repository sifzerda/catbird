// ViewModels/MainViewModel.DeviceMonitoring.cs

using System.Windows;
using System.Windows.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Catbird.Services.Audio.Devices;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private AudioDeviceMonitor? audioDeviceMonitor;
    private DispatcherTimer? deviceRefreshTimer;
    private Dispatcher? deviceMonitorDispatcher;

    // Initialise automatic device monitoring

    private void InitialiseDeviceMonitoring()
    {
        if (audioDeviceMonitor != null)
            return;

        deviceMonitorDispatcher = Application.Current.Dispatcher;

        deviceRefreshTimer = new DispatcherTimer(
            DispatcherPriority.Background, deviceMonitorDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };

        deviceRefreshTimer.Tick += DeviceRefreshTimer_Tick;

        try
        {
            audioDeviceMonitor = new AudioDeviceMonitor();
            audioDeviceMonitor.DevicesChanged += AudioDeviceMonitor_DevicesChanged;
        }
        catch (COMException ex)
        {
            DisposeDeviceMonitoring();

            Debug.WriteLine($"Audio device monitoring unavailable: {ex.Message}");
        }
    }

    // Marshal Windows notifications onto the UI thread

    private void AudioDeviceMonitor_DevicesChanged(object? sender, EventArgs e)
    {
        var dispatcher = deviceMonitorDispatcher;

        if (dispatcher == null || dispatcher.HasShutdownStarted)
            return;

        _ = dispatcher.InvokeAsync(() =>
        {
            if (deviceRefreshTimer == null)
                return;

            deviceRefreshTimer.Stop();
            deviceRefreshTimer.Start();
        }, DispatcherPriority.Background);
    }

    // Debounced device refresh

    private void DeviceRefreshTimer_Tick(object? sender, EventArgs e)
    {
        if (!CanChangeDevices || IsProjectBusy || isRefreshingDevices)
            return;

        deviceRefreshTimer?.Stop();

        RefreshDevices();
    }

    // Release monitoring resources

    public void DisposeDeviceMonitoring()
    {
        if (deviceRefreshTimer != null)
        {
            deviceRefreshTimer.Stop();
            deviceRefreshTimer.Tick -= DeviceRefreshTimer_Tick;
            deviceRefreshTimer = null;
        }

        if (audioDeviceMonitor != null)
        {
            audioDeviceMonitor.DevicesChanged -= AudioDeviceMonitor_DevicesChanged;

            try
            {
                audioDeviceMonitor.Dispose();
            }
            catch (COMException ex)
            {
                Debug.WriteLine($"Audio device monitoring cleanup failed: {ex.Message}");
            }
            finally
            {
                audioDeviceMonitor = null;
            }
        }

        deviceMonitorDispatcher = null;
    }
}