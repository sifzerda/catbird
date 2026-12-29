// Services/Audio/Devices/AudioDeviceMonitor.cs

using NAudio.CoreAudioApi;

namespace Catbird.Services.Audio.Devices;

public sealed class AudioDeviceMonitor : IDisposable
{
    private readonly MMDeviceEnumerator enumerator = new();
    private readonly MMDeviceNotificationClient notifications;

    public event EventHandler? DevicesChanged;

    public AudioDeviceMonitor()
    {
        notifications = enumerator.CreateNotificationClient(
            useSynchronizationContext: false);

        notifications.DeviceAdded += (_, _) => NotifyDevicesChanged();
        notifications.DeviceRemoved += (_, _) => NotifyDevicesChanged();
        notifications.DeviceStateChanged += (_, _) => NotifyDevicesChanged();
        notifications.DefaultDeviceChanged += (_, _) => NotifyDevicesChanged();
    }

    private void NotifyDevicesChanged() =>
        DevicesChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        notifications.Dispose();
        enumerator.Dispose();
    }
}
