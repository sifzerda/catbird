using System.Diagnostics;
using System.IO;
using Catbird.Models;
using Catbird.Services.Audio;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private AudioFileWriter? checkpointWriter;

    private long lastCheckpointFrames;

    private int checkpointFailures;

    private bool checkpointWarningShown;

    // Register the writer belonging to the active recording

    private void RegisterCheckpointWriter(AudioFileWriter writer)
    {
        Volatile.Write(ref checkpointWriter, writer);
    }

    // Reset checkpoint state before recording

    private void ResetRecordingCheckpoints()
    {
        Volatile.Write(ref checkpointWriter, null);

        lastCheckpointFrames = 0;

        checkpointFailures = 0;

        checkpointWarningShown = false;
    }

    // Persist the latest successfully flushed audio position

    private void SaveRecordingCheckpoint(RecordingSession session)
    {
        var writer = Volatile.Read(ref checkpointWriter);

        if (writer == null)
            return;

        if (!session.IsRecording || session.RequiresRecovery)
            return;

        long frames = writer.CheckpointFrames;

        if (frames <= lastCheckpointFrames)
            return;

        long previousFrames = session.FrameCount;

        try
        {
            session.FrameCount = frames;

            session.HasUnsavedChanges = true;

            sessionStorage.SaveMetadata(session);

            lastCheckpointFrames = frames;

            checkpointFailures = 0;

            checkpointWarningShown = false;
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            session.FrameCount = previousFrames;

            checkpointFailures++;

            Debug.WriteLine(
                $"Recording checkpoint failed: {ex.Message}");

            if (!checkpointWarningShown)
            {
                checkpointWarningShown = true;

                StatusMessage =
                    "Recording continues - recovery checkpoint failed";
            }

            if (checkpointFailures >= 3)
            {
                RequestRecordingStop(
                    Catbird.Models.Audio.RecordingStopReason.StorageError,
                    "Catbird could not save recording recovery information. " +
                    "Recording has been stopped to protect captured audio.");
            }
        }
    }

    // Release the completed writer reference

    private void ClearRecordingCheckpoints()
    {
        Volatile.Write(ref checkpointWriter, null);
    }
}