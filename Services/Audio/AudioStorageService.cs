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

    // Capture both values from one length observation. Never cache across operations.
    public readonly record struct AudioExtent(long Frames, long TrailingBytes);

    public AudioExtent InspectAudio(RecordingSession session)
    {
        var format = GetFormat(session);
        long bytes = new FileInfo(session.AudioPath).Length;
        return new AudioExtent(format.GetFramesFromBytes(bytes), bytes % format.BytesPerFrame);
    }

    public long ValidateRecording(RecordingSession session)
    {
        var extent = InspectAudio(session);
        if (extent.TrailingBytes != 0)
            throw new InvalidDataException($"The recording contains {extent.TrailingBytes} incomplete bytes.");
        if (extent.Frames < session.FrameCount)
            throw new InvalidDataException("The recording contains fewer frames than expected.");
        return extent.Frames;
    }

    public AudioExtent? InspectWorkspace(RecordingSession session, bool preserveEditingView)
    {
        AudioExtent extent;
        try { extent = InspectAudio(session); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        if (!preserveEditingView && !session.IsDemo && !session.RequiresRecovery &&
            session.FrameCount != extent.Frames)
        {
            session.FrameCount = extent.Frames;
            session.HasUnsavedChanges = true;
        }
        return extent;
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
