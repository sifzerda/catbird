using Catbird.Models.Audio;

namespace Catbird.Models;

public sealed class ApplicationSettings
{
    public int Version { get; set; } = 1;

    public AudioHostType SelectedAudioHost { get; set; }
        = AudioHostType.Wasapi;

    public bool LoopPlayback { get; set; }

    public double PlaybackVolume { get; set; } = 1.0;

    public Dictionary<AudioHostType, AudioHostPreferences> AudioPreferences
    {
        get;
        set;
    } = new();
}