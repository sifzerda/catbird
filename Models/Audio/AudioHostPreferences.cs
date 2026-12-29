namespace Catbird.Models.Audio;

public sealed class AudioHostPreferences
{
    public AudioDeviceInfo? RecordingDevice { get; set; }

    public AudioDeviceInfo? PlaybackDevice { get; set; }

    public RecordingFormat? RecordingFormat { get; set; }
}