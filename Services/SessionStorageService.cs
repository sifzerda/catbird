using System.IO;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SessionStorageService
{
    private readonly SessionMetadataService metadataService = new();

    public string SessionsDirectory { get; }

    public List<string> LoadErrors { get; } = new();

    public List<string> MetadataRecoveryMessages { get; } = new();

    public SessionStorageService()
    {
        string appData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        SessionsDirectory = Path.Combine(
            appData, "Catbird", "Sessions");

        Directory.CreateDirectory(SessionsDirectory);
    }

    // Create a new session

    public RecordingSession CreateSession(string name)
    {
        var metadata = new RecordingSessionMetadata
        {
            Name = name
        };

        string directory = Path.Combine(
            SessionsDirectory, metadata.Id.ToString("N"));

        Directory.CreateDirectory(directory);

        var session = new RecordingSession(metadata, directory);

        SaveMetadata(session);

        return session;
    }

    // Save recording metadata

    public void SaveMetadata(RecordingSession session)
    {
        if (session.IsDemo || session.RequiresRecovery)
            return;

        metadataService.Save(session);
    }

    // Discover and restore previous sessions

    public List<RecordingSession> LoadSessions()
    {
        LoadErrors.Clear();

        MetadataRecoveryMessages.Clear();

        var sessions = new List<RecordingSession>();

        foreach (string directory in
            Directory.EnumerateDirectories(SessionsDirectory))
        {
            if (Path.GetFileName(directory).StartsWith(
                ".discard-", StringComparison.OrdinalIgnoreCase))
            {
                LoadErrors.Add(
                    $"Incomplete recording cleanup: {directory}");

                continue;
            }

            try
            {
                var metadata = metadataService.Load(
                    directory, out string? recoveryMessage);

                if (recoveryMessage != null)
                {
                    metadata.HasUnsavedChanges = true;

                    metadata.IsOpen = true;

                    MetadataRecoveryMessages.Add(
                        $"{metadata.Name}: {recoveryMessage}");
                }

                var session = new RecordingSession(
                    metadata, directory);

                sessions.Add(session);
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is InvalidDataException ||
                ex is UnauthorizedAccessException ||
                ex is JsonException ||
                ex is ArgumentException ||
                ex is OverflowException)
            {
                LoadErrors.Add($"{directory}: {ex.Message}");
            }
        }

        return sessions
            .OrderBy(session => session.CreatedAt)
            .ToList();
    }

    // Retrieve available session storage

    public long GetAvailableDiskSpace()
    {
        string? root = Path.GetPathRoot(SessionsDirectory);

        if (string.IsNullOrWhiteSpace(root))
            throw new IOException("Unable to determine the session storage drive.");

        return new DriveInfo(root).AvailableFreeSpace;
    }
}