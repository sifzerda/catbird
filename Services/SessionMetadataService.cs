using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SessionMetadataService
{
    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    // Enforce presence during deserialisation without changing other metadata consumers.
    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type != typeof(RecordingSessionMetadata)) return;
            foreach (var property in info.Properties)
            {
                if (property.Name is nameof(RecordingSessionMetadata.Id)
                    or nameof(RecordingSessionMetadata.SampleRate)
                    or nameof(RecordingSessionMetadata.Channels)
                    or nameof(RecordingSessionMetadata.BitsPerSample)
                    or nameof(RecordingSessionMetadata.FrameCount))
                    property.IsRequired = true;
            }
        });
        return new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = resolver };
    }

    // Save metadata using a temporary file and backup

    public void Save(RecordingSession session)
    {
        string path = session.MetadataPath;
        string backupPath = path + ".bak";
        string temporaryPath = path + ".tmp";

        Directory.CreateDirectory(session.SessionDirectory);

        var metadata = session.ToMetadata();

        Validate(metadata, session.SessionDirectory);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions);

        WriteDurableFile(temporaryPath, json);

        if (!File.Exists(path))
        {
            File.Move(temporaryPath, path);

            if (!File.Exists(backupPath))
                WriteBackup(backupPath, json);

            return;
        }

        // Only rotate valid primary metadata into the backup

        bool validPrimary = TryRead(path, session.SessionDirectory, out var previous, out var readError);

        if (readError is UnauthorizedAccessException || (readError is IOException && readError is not FileNotFoundException))
        {
            throw readError;
        }

        bool formatChanged = previous != null &&
            (previous.SampleRate != metadata.SampleRate ||
             previous.Channels != metadata.Channels ||
             previous.BitsPerSample != metadata.BitsPerSample);

        bool startingRecording = metadata.WasRecording && metadata.FrameCount == 0;

        if (validPrimary && !formatChanged && !startingRecording)
        {
            File.Replace(temporaryPath, path, backupPath);
        }
        else
        {
            // Preserve damaged metadata separately

            if (!validPrimary)
            {
                string damagedPath = path + $".corrupt-{Guid.NewGuid():N}";

                File.Replace(temporaryPath, path, damagedPath);
            }
            else
            {
                File.Replace(temporaryPath, path,
                    null);
            }

            // Ensure a new recording has the correct format backup

            if (formatChanged || startingRecording || !File.Exists(backupPath))
            {
                WriteBackup(backupPath, json);
            }
        }
    }

    // Load primary metadata or recover from an alternative

    public RecordingSessionMetadata Load(string directory, out string? recoveryMessage)
    {
        string path = Path.Combine(directory, "session.json");
        recoveryMessage = null;

        if (TryRead(path, directory, out var primary, out var primaryError))
            return primary!;

        // A primary file locked by another process should not be replaced

        if (primaryError is UnauthorizedAccessException ||
            (primaryError is IOException && primaryError is not FileNotFoundException))
            throw primaryError;

        if (TryRead(path + ".tmp", directory, out var temporary, out _))
        {
            recoveryMessage = "Recovered session metadata from an interrupted save.";

            return temporary!;
        }

        if (TryRead(path + ".bak", directory, out var backup, out _))
        {
            recoveryMessage = "Recovered session metadata from backup.";

            return backup!;
        }

        throw new InvalidDataException($"No valid session metadata was found. " + $"{primaryError?.Message}");
    }

    // Read and validate a metadata file

    private static bool TryRead(
        string path,
        string directory,
        out RecordingSessionMetadata? metadata,
        out Exception? error)
    {
        metadata = null;
        error = null;

        try
        {
            string json = File.ReadAllText(path);

            var result = JsonSerializer.Deserialize<RecordingSessionMetadata>(
                json, JsonOptions);

            if (result == null)
                throw new InvalidDataException("Empty session metadata.");

            Validate(result, directory);

            metadata = result;

            return true;
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is InvalidDataException ||
            ex is UnauthorizedAccessException ||
            ex is JsonException ||
            ex is ArgumentException ||
            ex is OverflowException)
        {
            error = ex;

            return false;
        }
    }

    // Validate session identity and audio format

    private static void Validate(
        RecordingSessionMetadata metadata,
        string directory)
    {
        if (metadata.Version != 1)
            throw new InvalidDataException($"Unsupported metadata version: {metadata.Version}.");

        if (metadata.Id == Guid.Empty)
            throw new InvalidDataException("Invalid recording ID.");

        string directoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));

        if (!string.Equals(
            metadata.Id.ToString("N"),
            directoryName,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Session ID does not match its directory.");
        }

        if (string.IsNullOrWhiteSpace(metadata.Name))
            throw new InvalidDataException("Recording name is missing.");

        if (metadata.SampleRate <= 0)
            throw new InvalidDataException("Invalid recording sample rate.");

        if (metadata.Channels is not (1 or 2))
            throw new InvalidDataException("Invalid channel count.");

        if (metadata.BitsPerSample != 32)
            throw new InvalidDataException("Unsupported internal audio format.");

        if (metadata.FrameCount < 0)
            throw new InvalidDataException("Invalid recording frame count.");

        if (!double.IsFinite(metadata.ZoomLevel) || metadata.ZoomLevel <= 0)
        {
            throw new InvalidDataException("Invalid waveform zoom level.");
        }

        if (!double.IsFinite(metadata.CursorPosition) ||
            !double.IsFinite(metadata.SelectionStart) ||
            !double.IsFinite(metadata.SelectionEnd) ||
            !double.IsFinite(metadata.ScrollPosition))
        {
            throw new InvalidDataException("Invalid recording position metadata.");
        }
    }

    // Write a standalone backup safely

    private static void WriteBackup(string path, byte[] json)
    {
        string temporaryPath = path + ".tmp";

        WriteDurableFile(temporaryPath, json);

        File.Move(temporaryPath, path, true);
    }

    // Flush metadata before replacing the destination file

    private static void WriteDurableFile(string path, byte[] data)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);

        stream.Write(data);

        stream.Flush(true);
    }
}