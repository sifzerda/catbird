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

    // Open an existing recording

    public AudioFileReader OpenReader(RecordingSession session)
    {
        if (!File.Exists(session.AudioPath))
            throw new FileNotFoundException("Recording file not found.", session.AudioPath);

        return new AudioFileReader(session.AudioPath, GetFormat(session));
    }

    // Determine whether audio exists

    public bool HasAudio(RecordingSession session)
    {
        if (session.IsDemo || !File.Exists(session.AudioPath))
            return false;

        var format = GetFormat(session);

        return new FileInfo(session.AudioPath).Length >= format.BytesPerFrame;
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

    // Estimate recording storage requirements

    public long EstimateStorage(RecordingSession session, TimeSpan duration)
    {
        return GetFormat(session).GetRequiredStorage(duration);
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
        const long reservedSpace = 1024L * 1024 * 1024;

        long availableBytes = GetAvailableStorage(session);

        long usableBytes = Math.Max(0, availableBytes - reservedSpace);

        var format = GetFormat(session);

        double remainingSeconds = (double)usableBytes / format.BytesPerSecond;

        return TimeSpan.FromSeconds(remainingSeconds);
    }
}