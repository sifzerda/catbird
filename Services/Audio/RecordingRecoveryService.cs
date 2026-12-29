using System.IO;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class RecordingRecoveryService
{
    public RecoveryResult? Inspect(RecordingSession session)
    {
        if (session.IsDemo)
            return null;

        string path = session.AudioPath;
        // Blank tabs normally have no PCM file. Avoid throwing on every startup.
        if (!session.RequiresRecovery && session.FrameCount == 0 && !File.Exists(path))
            return null;

        if (session.BitsPerSample != 32)
        {
            return CreateFailure(
                session,
                "Unsupported internal audio format.");
        }

        try
        {
            var format = new AudioFormat(
                session.SampleRate,
                session.Channels);

            // Reject files currently being written by another process.

            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long fileSize = RandomAccess.GetLength(handle);

            long actualFrames = format.GetFramesFromBytes(fileSize);

            long incompleteBytes = fileSize % format.BytesPerFrame;

            long previousFrames = session.FrameCount;

            bool interrupted = session.RequiresRecovery;

            bool metadataMismatch = actualFrames != previousFrames;

            if (!interrupted &&
                !metadataMismatch &&
                incompleteBytes == 0)
            {
                return null;
            }

            if (actualFrames == 0)
            {
                return CreateFailure(
                    session,
                    "No complete audio frames were found.");
            }

            // A shortened file could indicate unexpected data loss.

            if (actualFrames < previousFrames)
            {
                return CreateFailure(
                    session,
                    $"Audio contains {previousFrames - actualFrames:N0} fewer frames than expected.");
            }

            TimeSpan duration = format.GetDuration(actualFrames);

            // Restore session information from the physical audio.

            session.FrameCount = actualFrames;
            session.HasUnsavedChanges = true;

            session.CurrentPosition = ClampTime(
                session.CurrentPosition, duration);

            session.SelectionStart = ClampTime(
                session.SelectionStart, duration);

            session.SelectionEnd = ClampTime(
                session.SelectionEnd, duration);

            if (session.SelectionEnd < session.SelectionStart)
                session.SelectionEnd = session.SelectionStart;

            session.IsRecording = false;

            session.RequiresRecovery = incompleteBytes > 0;

            session.IsOpen = true;

            string message = incompleteBytes > 0
                ? $"Recovered complete frames. {incompleteBytes} trailing bytes require attention."
                : "Recording recovered successfully.";

            session.RecoveryMessage = message;

            return new RecoveryResult
            {
                SessionId = session.Id,
                RecordingName = session.Name,

                Recovered = true,
                RequiresAttention = incompleteBytes > 0,

                PreviousFrameCount = previousFrames,
                RecoveredFrameCount = actualFrames,

                RecoveredDuration = duration,
                IncompleteBytes = incompleteBytes,

                Message = message
            };
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            if (!session.RequiresRecovery && session.FrameCount == 0) return null;
            return CreateFailure(session, "The recording audio file is missing.");
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException ||
            ex is ArgumentException ||
            ex is OverflowException)
        {
            return CreateFailure(session, ex.Message);
        }
    }

    // Prevent invalid cursor and selection positions

    private static TimeSpan ClampTime(
        TimeSpan position, TimeSpan duration)
    {
        long ticks = Math.Clamp(
            position.Ticks,
            0L,
            duration.Ticks);

        return TimeSpan.FromTicks(ticks);
    }

    // Flag unresolved recovery problems

    private static RecoveryResult CreateFailure(
        RecordingSession session, string message)
    {
        session.RequiresRecovery = true;
        session.RecoveryMessage = message;
        session.IsOpen = true;

        return new RecoveryResult
        {
            SessionId = session.Id,
            RecordingName = session.Name,

            Recovered = false,
            RequiresAttention = true,

            PreviousFrameCount = session.FrameCount,

            Message = message
        };
    }
}