using Catbird.Models.Audio;

namespace Catbird.Services.Audio.Devices;

public sealed class AudioHostService
{
    private static readonly AudioHostInfo[] Hosts =
    [
        new AudioHostInfo
        {
            Type = AudioHostType.Wasapi,
            Name = "Windows WASAPI",
            Description = "Windows shared audio and system playback capture.",
            SupportsLoopback = true,
            IsAvailable = true
        },

        new AudioHostInfo
        {
            Type = AudioHostType.MME,
            Name = "MME",
            Description = "Traditional Windows multimedia audio devices.",
            SupportsLoopback = false,
            IsAvailable = true
        },

        new AudioHostInfo
        {
            Type = AudioHostType.DirectSound,
            Name = "Windows DirectSound",
            Description = "DirectSound inputs with WASAPI playback.",
            SupportsLoopback = false,
            IsAvailable = true
        },

        new AudioHostInfo
        {
            Type = AudioHostType.WasapiExclusive,
            Name = "WASAPI Exclusive",
            Description = "Exclusive access to compatible audio devices.",
            SupportsLoopback = false,
            IsAvailable = false
        },

        new AudioHostInfo
        {
            Type = AudioHostType.ApplicationLoopback,
            Name = "Application Audio",
            Description = "Capture audio from an individual application.",
            SupportsLoopback = true,
            IsAvailable = false
        },

        new AudioHostInfo
        {
            Type = AudioHostType.Asio,
            Name = "ASIO",
            Description = "ASIO interface inputs with WASAPI playback.",
            SupportsLoopback = false,
            IsAvailable = true
        }
    ];

    public IReadOnlyList<AudioHostInfo> GetHosts()
    {
        return Hosts;
    }

    public IReadOnlyList<AudioHostInfo> GetAvailableHosts()
    {
        return Hosts.Where(host => host.IsAvailable).ToArray();
    }

    public AudioHostInfo GetDefaultHost()
    {
        return Hosts.First(host => host.Type == AudioHostType.Wasapi);
    }
}