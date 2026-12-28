using System.IO;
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

        if (!File.Exists(session.AudioPath))
            throw new FileNotFoundException("The recording audio file is missing.",
                session.AudioPath);

        long incompleteBytes = storage.GetIncompleteBytes(session);

        if (incompleteBytes != 0)
        {
            throw new InvalidDataException($"The recording contains {incompleteBytes} incomplete bytes.");
        }

        long frames = storage.GetFrameCount(session);

        if (frames < session.FrameCount)
        {
            throw new InvalidDataException("The recording contains fewer frames than expected.");
        }

        return frames;
    }
}