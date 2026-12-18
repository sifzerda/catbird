namespace Catbird.Models.Audio;

public enum AudioHostType
{
    MME,
    DirectSound,
    Wasapi,
    WasapiExclusive,
    ApplicationLoopback,
    Asio
}