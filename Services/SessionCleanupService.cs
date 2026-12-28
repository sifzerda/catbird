using System.IO;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SessionCleanupService
{
    private static readonly HashSet<string> AllowedFiles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "audio.pcm",
            "waveform.peaks",
            "edits.json",
            "edits.json.bak",
            "edits.json.tmp",
            "session.json.bak",
            "session.json",
            "session.json.tmp"
        };

    private readonly string sessionsDirectory;

    public SessionCleanupService(string sessionsDirectory)
    {
        this.sessionsDirectory = Path.GetFullPath(sessionsDirectory);
    }

    // Calculate recording storage usage

    public long GetSessionSize(RecordingSession session)
    {
        string directory = ValidateDirectory(session);

        return Directory.EnumerateFiles(directory)
            .Sum(file => new FileInfo(file).Length);
    }

    // Permanently discard an internal recording

    public void Discard(RecordingSession session)
    {
        if (session.IsRecording)
            throw new InvalidOperationException(
                "Cannot discard an active recording.");

        if (session.RequiresRecovery)
            throw new InvalidOperationException(
                "Recover this recording before discarding it.");

        string directory = ValidateDirectory(session);

        string[] files = Directory.GetFiles(directory);

        // Reject unexpected directories

        if (Directory.EnumerateDirectories(directory).Any())
            throw new IOException(
                "Unexpected subdirectories were found in this session.");

        // Verify all files before removing anything

        foreach (string file in files)
        {
            string name = Path.GetFileName(file);

            if (!AllowedFiles.Contains(name) && !Catbird.Services.Audio.Editing.ClipFiles.IsClip(name))
                throw new IOException($"Unexpected session file: {name}");

            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked files cannot be discarded.");

            using var check = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None);
        }

        // Move outside active session naming before cleanup

        string pendingDirectory = Path.Combine(
            sessionsDirectory,
            $".discard-{session.Id:N}-{Guid.NewGuid():N}");

        Directory.Move(directory, pendingDirectory);

        try
        {
            foreach (string file in files)
            {
                string target = Path.Combine(
                    pendingDirectory,
                    Path.GetFileName(file));

                File.Delete(target);
            }

            Directory.Delete(pendingDirectory, false);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            throw new IOException(
                $"Cleanup was interrupted. Remaining files are located in:\n{pendingDirectory}",
                ex);
        }
    }

    // Validate recording identity and location

    private string ValidateDirectory(RecordingSession session)
    {
        if (session.IsDemo)
            throw new InvalidOperationException(
                "Demo recordings cannot be discarded.");

        string directory = Path.GetFullPath(session.SessionDirectory);

        string expectedDirectory = Path.Combine(
            sessionsDirectory,
            session.Id.ToString("N"));

        if (!string.Equals(
            directory, expectedDirectory, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Invalid recording directory.");
        }

        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(
                "The recording directory could not be found.");

        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException(
                "Linked directories cannot be discarded.");

        string metadataPath = Path.Combine(directory, "session.json");

        if (!File.Exists(metadataPath))
            throw new IOException("Recording metadata is missing.");

        if ((File.GetAttributes(metadataPath) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked metadata cannot be used.");

        string json = File.ReadAllText(metadataPath);

        var metadata = JsonSerializer.Deserialize<RecordingSessionMetadata>(json);

        if (metadata == null || metadata.Id != session.Id)
            throw new IOException("Recording identity verification failed.");

        if (metadata.WasRecording)
            throw new IOException("This recording may require recovery.");

        return directory;
    }
}
