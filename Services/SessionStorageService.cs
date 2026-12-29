using System.IO;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SessionStorageService
{
    private readonly SessionMetadataService metadataService = new();

    public RecordingFolders Folders { get; }
    public string SessionsDirectory => Folders.Active;

    public List<string> LoadErrors { get; } = new();

    public List<string> MetadataRecoveryMessages { get; } = new();

    public SessionStorageService() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catbird")) { }

    public SessionStorageService(string settingsDirectory)
    {
        Folders = new RecordingFolders(settingsDirectory);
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

        if (Folders.Warning is string warning) LoadErrors.Add(warning);
        var seen = new HashSet<Guid>();
        foreach (string directory in Folders.Discover(LoadErrors))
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
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Skipping linked session directory.");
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

                if (seen.Add(session.Id)) sessions.Add(session);
                else LoadErrors.Add($"Duplicate session ID skipped: {directory}");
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