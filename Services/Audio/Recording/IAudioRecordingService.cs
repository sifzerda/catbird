using Catbird.Models;
using Catbird.Models.Audio;

namespace Catbird.Services.Audio.Recording;

public interface IAudioRecordingService
{
    long FramesRecorded { get; }

    AudioLevelMeterService LevelMeter { get; }

    RecordingPauseController PauseController { get; }

    LiveWaveformBuffer LiveWaveform { get; }

    Task RecordAsync(
        AudioDeviceInfo device,
        RecordingSession session,
        AudioFileWriter writer,
        CancellationToken cancellationToken);
}