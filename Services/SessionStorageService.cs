using System.IO;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SessionStorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string SessionsDirectory { get; }

    public List<string> LoadErrors { get; } = new();

    public SessionStorageService()
    {
        string appData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        SessionsDirectory = Path.Combine(appData, "Catbird", "Sessions");

        Directory.CreateDirectory(SessionsDirectory);
    }

    // Create session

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

    // Save session metadata

    public void SaveMetadata(RecordingSession session)
    {
        if (session.IsDemo || session.RequiresRecovery)
            return;

        Directory.CreateDirectory(session.SessionDirectory);

        string json = JsonSerializer.Serialize(session.ToMetadata(), JsonOptions);
        string temporaryPath = session.MetadataPath + ".tmp";

        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, session.MetadataPath, true);
    }

    // Discover previous sessions

    public List<RecordingSession> LoadSessions()
    {
        LoadErrors.Clear();

        var sessions = new List<RecordingSession>();

        foreach (string directory in Directory.EnumerateDirectories(SessionsDirectory))
        {
            if (Path.GetFileName(directory).StartsWith(
    ".discard-", StringComparison.OrdinalIgnoreCase))
            {
                LoadErrors.Add($"Incomplete recording cleanup: {directory}");
                continue;
            }
            string metadataPath = Path.Combine(directory, "session.json");

            if (!File.Exists(metadataPath))
            {
                LoadErrors.Add($"Missing metadata: {directory}");
                continue;
            }

            try
            {
                string json = File.ReadAllText(metadataPath);

                var metadata = JsonSerializer.Deserialize<RecordingSessionMetadata>(
                    json, JsonOptions);

                if (metadata == null)
                    throw new InvalidDataException("Empty session metadata.");

                if (metadata.SampleRate <= 0 ||
                    metadata.Channels <= 0 ||
                    metadata.FrameCount < 0)
                {
                    throw new InvalidDataException("Invalid audio format.");
                }

                if (metadata.Id.ToString("N") != Path.GetFileName(directory))
                    throw new InvalidDataException("Session ID mismatch.");

                sessions.Add(new RecordingSession(metadata, directory));
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is JsonException ||
                ex is ArgumentException ||
                ex is OverflowException)
            {
                LoadErrors.Add($"{directory}: {ex.Message}");
            }
        }

        return sessions.OrderBy(session => session.CreatedAt).ToList();
    }

    // Available storage

    public long GetAvailableDiskSpace()
    {
        string? root = Path.GetPathRoot(SessionsDirectory);

        if (string.IsNullOrWhiteSpace(root))
            return 0;

        return new DriveInfo(root).AvailableFreeSpace;
    }
}