using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Devices;

public sealed class AudioDeviceService
{
    // Use one snapshot per refresh. Every WASAPI render endpoint already
    // appears as a loopback input, with the same ID and default flag.
    public (IReadOnlyList<AudioDeviceInfo> Inputs, IReadOnlyList<AudioDeviceInfo> Outputs)
        GetDevices(AudioHostType host)
    {
        var inputs = GetRecordingDevices(host);
        var outputs = host == AudioHostType.Wasapi
            ? PlaybackFromLoopbacks(inputs)
            : GetPlaybackDevices(host);
        return (inputs, outputs);
    }

    public static IReadOnlyList<AudioDeviceInfo> PlaybackFromLoopbacks(IEnumerable<AudioDeviceInfo> inputs) =>
        inputs.Where(device => device.Host == AudioHostType.Wasapi && device.IsLoopback)
            .Select(device => new AudioDeviceInfo
            {
                Id = device.Id,
                Name = device.Name,
                Host = AudioHostType.Wasapi,
                DeviceType = AudioDeviceType.Output,
                IsDefault = device.IsDefault
            }).ToArray();

    // Retrieve available recording devices

    public IReadOnlyList<AudioDeviceInfo> GetRecordingDevices(
        AudioHostType host)
    {
        return host switch
        {
            AudioHostType.Wasapi => GetWasapiRecordingDevices(),
            AudioHostType.MME => GetMmeRecordingDevices(),
            AudioHostType.DirectSound => DirectSoundInput.Enumerate(),
            AudioHostType.Asio => AsioInputs.Enumerate(),

            _ => Array.Empty<AudioDeviceInfo>()
        };
    }

    // Retrieve available playback devices

    public IReadOnlyList<AudioDeviceInfo> GetPlaybackDevices(AudioHostType host)
    {
        return host switch
        {
            AudioHostType.Wasapi => GetWasapiPlaybackDevices(),
            AudioHostType.MME => GetMmePlaybackDevices(),
            AudioHostType.DirectSound => GetWasapiPlaybackDevices(),
            AudioHostType.Asio => GetWasapiPlaybackDevices(),

            _ => Array.Empty<AudioDeviceInfo>()
        };
    }

    // WASAPI recording inputs and loopback sources

    private static List<AudioDeviceInfo> GetWasapiRecordingDevices()
    {
        var devices = new List<AudioDeviceInfo>();

        using var enumerator = new MMDeviceEnumerator();

        string? defaultInput = GetDefaultDeviceId(enumerator, DataFlow.Capture);
        string? defaultOutput = GetDefaultDeviceId(enumerator, DataFlow.Render);

        // Physical and virtual recording inputs

        var inputs = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);

        foreach (var device in inputs)
        {
            using (device)
            {
                devices.Add(new AudioDeviceInfo
                {
                    Id = device.ID,
                    Name = device.FriendlyName,
                    Host = AudioHostType.Wasapi,
                    DeviceType = AudioDeviceType.Input,
                    IsDefault = device.ID == defaultInput
                });
            }
        }

        // System audio loopback sources

        var outputs = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

        foreach (var device in outputs)
        {
            using (device)
            {
                devices.Add(new AudioDeviceInfo
                {
                    Id = device.ID,
                    Name = device.FriendlyName,
                    Host = AudioHostType.Wasapi,
                    DeviceType = AudioDeviceType.Loopback,
                    IsDefault = device.ID == defaultOutput
                });
            }
        }

        return devices;
    }

    // WASAPI playback outputs

    private static List<AudioDeviceInfo> GetWasapiPlaybackDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        using var enumerator = new MMDeviceEnumerator();
        string? defaultOutput = GetDefaultDeviceId(enumerator, DataFlow.Render);
        var outputs = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

        foreach (var device in outputs)
        {
            using (device)
            {
                devices.Add(new AudioDeviceInfo
                {
                    Id = device.ID,
                    Name = device.FriendlyName,
                    Host = AudioHostType.Wasapi,
                    DeviceType = AudioDeviceType.Output,
                    IsDefault = device.ID == defaultOutput
                });
            }
        }

        return devices;
    }

    // Default Windows audio endpoint

    private static string? GetDefaultDeviceId(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try
        {
            using var device = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);

            return device.ID;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    // MME recording inputs

    private static List<AudioDeviceInfo> GetMmeRecordingDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        int count = WaveIn.DeviceCount;

        for (int i = 0; i < count; i++)
        {
            var capabilities = WaveIn.GetCapabilities(i);

            devices.Add(new AudioDeviceInfo
            {
                Id = $"mme-input-{i}",
                Name = capabilities.ProductName,
                Host = AudioHostType.MME,
                DeviceType = AudioDeviceType.Input,
                DeviceNumber = i
            });
        }

        return devices;
    }

    // MME playback outputs

    private static List<AudioDeviceInfo> GetMmePlaybackDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        int count = WaveOut.DeviceCount;

        for (int i = 0; i < count; i++)
        {
            var capabilities = WaveOut.GetCapabilities(i);

            devices.Add(new AudioDeviceInfo
            {
                Id = $"mme-output-{i}",
                Name = capabilities.ProductName,
                Host = AudioHostType.MME,
                DeviceType = AudioDeviceType.Output,
                DeviceNumber = i
            });
        }

        return devices;
    }
}