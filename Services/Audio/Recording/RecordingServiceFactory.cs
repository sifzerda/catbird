using Catbird.Models.Audio;

namespace Catbird.Services.Audio.Recording;

public static class RecordingServiceFactory
{
    // Select the appropriate recording engine

    public static IAudioRecordingService Create(
        AudioDeviceInfo device,
        RecordingFormat format)
    {
        return device.Host switch
        {
            AudioHostType.Wasapi => new WasapiRecordingService(),
            AudioHostType.MME => new MmeRecordingService(format),
            AudioHostType.DirectSound => new DirectSoundRecordingService(format),
            AudioHostType.Asio => new AsioRecordingService(format),

            _ => throw new NotSupportedException($"The audio host '{device.Host}' is not supported.")
        };
    }

    // Determine whether the selected host supports recording

    public static bool IsSupported(AudioHostType host)
    {
        return host is AudioHostType.Wasapi or AudioHostType.MME or AudioHostType.DirectSound or AudioHostType.Asio;
    }
}