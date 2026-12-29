using Catbird.Models;

namespace Catbird.Services.Audio.Recording;

public sealed class RecordingInterruptionService
{
    private readonly AudioStorageService storage;

    public RecordingInterruptionService(AudioStorageService storage)
    {
        this.storage = storage;
    }

    // Validate audio remaining after a recording interruption

    public long InspectRecording(RecordingSession session)
    {
        if (session.IsDemo)
            throw new InvalidOperationException("Demo recordings cannot be interrupted.");

        return storage.ValidateRecording(session);
    }
}
