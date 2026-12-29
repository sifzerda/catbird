using System.IO;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class AudioStorageService
{
    // Retrieve internal audio format

    public AudioFormat GetFormat(RecordingSession session)
    {
        if (session.BitsPerSample != 32)
            throw new InvalidDataException("Unsupported internal audio format.");

        return new AudioFormat(session.SampleRate, session.Channels);
    }

    // Create a recording writer

    public AudioFileWriter CreateWriter(RecordingSession session)
    {
        if (session.IsDemo)
            throw new InvalidOperationException("Cannot record into the demo session.");

        return new AudioFileWriter(session.AudioPath, GetFormat(session));
    }

    // Calculate actual number of recorded frames

    public long GetFrameCount(RecordingSession session)
    {
        if (!File.Exists(session.AudioPath))
            return 0;

        var format = GetFormat(session);

        long fileSize = new FileInfo(session.AudioPath).Length;

        return format.GetFramesFromBytes(fileSize);
    }

    // Detect partial frames

    public long GetIncompleteBytes(RecordingSession session)
    {
        if (!File.Exists(session.AudioPath))
            return 0;

        var format = GetFormat(session);

        long fileSize = new FileInfo(session.AudioPath).Length;

        return fileSize % format.BytesPerFrame;
    }

    // Synchronise session with actual audio file

    public void RefreshSession(RecordingSession session)
    {
        if (session.IsDemo || session.RequiresRecovery)
            return;

        if (!File.Exists(session.AudioPath))
        {
            if (session.FrameCount > 0)
                throw new FileNotFoundException("Session audio is missing.", session.AudioPath);

            return;
        }

        long actualFrames = GetFrameCount(session);

        if (session.FrameCount != actualFrames)
        {
            session.FrameCount = actualFrames;
            session.HasUnsavedChanges = true;
        }
    }

    // Determine available disk space

    public long GetAvailableStorage(RecordingSession session)
    {
        string? root = Path.GetPathRoot(session.SessionDirectory);

        if (string.IsNullOrWhiteSpace(root))
            throw new IOException("Unable to determine the recording drive.");

        return new DriveInfo(root).AvailableFreeSpace;
    }

    // Estimate remaining recording time

    public TimeSpan GetRemainingRecordingTime(RecordingSession session)
    {
        return RecordingCapacity.Remaining(GetAvailableStorage(session), GetFormat(session));
    }
}
