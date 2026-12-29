using System.IO;
using Catbird.Services.Audio.Editing;
using System.IO.Compression;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services;

public sealed class ProjectFileService
{
    private const int BufferSize = 131072;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    // Save project

    public async Task SaveAsync(
        RecordingSession session,
        string destination,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(session.AudioPath))
            throw new FileNotFoundException("The recording audio file is missing.");

        if (session.FrameCount <= 0)
            throw new InvalidOperationException("The recording contains no audio.");

        var project = CatbirdProject.FromSession(session);
        string[] clips = File.Exists(session.EditsPath)
            ? EditStore.ReferencedClips(session.EditsPath).ToArray() : Array.Empty<string>();
        if (clips.Length > 0) project.Version = 2;

        long expectedBytes = ValidateProject(project);

        long actualBytes = new FileInfo(session.AudioPath).Length;

        if (actualBytes != expectedBytes)
            throw new InvalidDataException(
                "The recording length does not match its metadata.");

        destination = Path.GetFullPath(destination);

        if (string.Equals(
            destination,
            Path.GetFullPath(session.AudioPath),
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "A project cannot replace its source audio.");
        }

        string temporaryPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(
                    stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    // Project metadata

                    var metadataEntry = archive.CreateEntry(
                        "project.json", CompressionLevel.NoCompression);

                    await using (var metadataStream = metadataEntry.Open())
                    {
                        await JsonSerializer.SerializeAsync(
                            metadataStream,
                            project,
                            JsonOptions,
                            cancellationToken);
                    }

                    // Original audio

                    await AddFileAsync(
                        archive,
                        session.AudioPath,
                        "audio.pcm",
                        cancellationToken);

                    // Editing history

                    if (File.Exists(session.EditsPath))
                    {
                        await AddFileAsync(
                            archive,
                            session.EditsPath,
                            "edits.json",
                            cancellationToken);
                        foreach (string name in clips)
                            await AddFileAsync(archive, Path.Combine(session.SessionDirectory, name), name, cancellationToken);
                    }
                }

                await stream.FlushAsync(cancellationToken);

                stream.Flush(true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            ProjectBackups.Publish(temporaryPath, destination, cancellationToken);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    // Add a file to the project

    private static async Task AddFileAsync(
        ZipArchive archive,
        string sourcePath,
        string entryName,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(
            entryName, CompressionLevel.NoCompression);

        await using var input = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        await using var output = entry.Open();

        await input.CopyToAsync(output, BufferSize, cancellationToken);
    }

    // Open an existing project

    public async Task<RecordingSession> OpenAsync(
        string projectPath,
        string sessionsDirectory,
        CancellationToken cancellationToken = default)
    {
        using var archive = ZipFile.OpenRead(projectPath);

        var metadataEntry = archive.GetEntry("project.json")
            ?? throw new InvalidDataException("Project metadata is missing.");

        var audioEntry = archive.GetEntry("audio.pcm")
            ?? throw new InvalidDataException("Project audio is missing.");

        if (metadataEntry.Length > 1024 * 1024)
            throw new InvalidDataException("Project metadata is too large.");

        CatbirdProject project;

        await using (var metadataStream = metadataEntry.Open())
        {
            project = await JsonSerializer.DeserializeAsync<CatbirdProject>(
                metadataStream,
                JsonOptions,
                cancellationToken)
                ?? throw new InvalidDataException("Invalid Catbird project.");
        }

        long expectedBytes = ValidateProject(project);

        if (audioEntry.Length != expectedBytes)
            throw new InvalidDataException("Project audio length is invalid.");

        var editsEntry = archive.GetEntry("edits.json");
        if (project.Version == 2 && editsEntry == null)
            throw new InvalidDataException("Project is missing the timeline for its pasted clips.");

        if (editsEntry != null && editsEntry.Length > 64L * 1024 * 1024)
            throw new InvalidDataException("Editing history is too large.");

        var metadata = new RecordingSessionMetadata
        {
            Id = Guid.NewGuid(),

            Name = project.Name,
            ProjectPath = Path.GetFullPath(projectPath),

            CreatedAt = project.CreatedAt,
            ModifiedAt = DateTimeOffset.UtcNow,

            SampleRate = project.SampleRate,
            Channels = project.Channels,
            BitsPerSample = project.BitsPerSample,
            FrameCount = project.FrameCount,

            CursorPosition = project.CurrentPosition,
            SelectionStart = project.SelectionStart,
            SelectionEnd = project.SelectionEnd,

            ZoomLevel = project.ZoomLevel,
            ScrollPosition = project.ScrollPosition,

            HasUnsavedChanges = false,
            IsOpen = true
        };

        string directory = Path.Combine(
            sessionsDirectory, metadata.Id.ToString("N"));

        if (Directory.Exists(directory))
            throw new IOException("The destination session already exists.");

        Directory.CreateDirectory(directory);

        var session = new RecordingSession(metadata, directory);

        try
        {
            await ExtractFileAsync(
                audioEntry,
                session.AudioPath,
                expectedBytes,
                cancellationToken);

            if (editsEntry != null)
            {
                await ExtractFileAsync(
                    editsEntry,
                    session.EditsPath,
                    editsEntry.Length,
                    cancellationToken);

                var clipNames = EditStore.ReferencedClips(session.EditsPath).ToArray();
                if ((project.Version == 2) != (clipNames.Length > 0))
                    throw new InvalidDataException("Project version does not match the pasted audio.");
                foreach (string name in clipNames)
                {
                    var entry = archive.GetEntry(name) ?? throw new InvalidDataException("Missing pasted audio.");
                    if (entry.Length <= 0 || entry.Length % (session.Channels * sizeof(float)) != 0 ||
                        entry.CompressedLength != entry.Length)
                        throw new InvalidDataException("Invalid pasted audio entry.");
                    await ExtractFileAsync(entry, Path.Combine(directory, name), entry.Length, cancellationToken);
                }

                // Validate and rebind the archive history before publishing this session.
                var restored = new Catbird.Services.Audio.Editing.SessionEditManager().GetOrCreate(session);
                restored.MarkSaved();
                Catbird.Services.Audio.Editing.EditStore.Save(session, restored);
                session.HasUnsavedChanges = false;
            }

            return session;
        }
        catch
        {
            // Only clean up the newly created import directory.

            if (Directory.Exists(directory))
                Directory.Delete(directory, true);

            throw;
        }
    }

    // Extract only an explicitly specified project entry

    private static async Task ExtractFileAsync(
        ZipArchiveEntry entry,
        string destination,
        long expectedBytes,
        CancellationToken cancellationToken)
    {
        await using var input = entry.Open();

        await using var output = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        byte[] buffer = new byte[BufferSize];

        long written = 0;

        while (true)
        {
            int bytesRead = await input.ReadAsync(
                buffer.AsMemory(), cancellationToken);

            if (bytesRead == 0)
                break;

            if (bytesRead > expectedBytes - written)
                throw new InvalidDataException("Invalid project entry size.");

            await output.WriteAsync(
                buffer.AsMemory(0, bytesRead), cancellationToken);

            written += bytesRead;
        }

        if (written != expectedBytes)
            throw new InvalidDataException("The project file is incomplete.");
    }

    // Validate project contents

    private static long ValidateProject(CatbirdProject project)
    {
        if (project.Application != "Catbird")
            throw new InvalidDataException("This is not a valid Catbird project.");

        if (project.Version is not (1 or 2))
            throw new InvalidDataException("Unsupported project version.");

        if (string.IsNullOrWhiteSpace(project.Name))
            throw new InvalidDataException("Invalid project name.");

        if (project.SampleRate is < 8000 or > 384000)
            throw new InvalidDataException("Invalid sample rate.");

        if (project.Channels is < 1 or > 2)
            throw new InvalidDataException("Unsupported channel count.");

        if (project.BitsPerSample != 32)
            throw new InvalidDataException("Unsupported internal audio format.");

        if (project.FrameCount <= 0)
            throw new InvalidDataException("The project contains no audio.");

        double duration = (double)project.FrameCount / project.SampleRate;

        if (duration >= TimeSpan.MaxValue.TotalSeconds)
            throw new InvalidDataException("Invalid recording duration.");

        project.CurrentPosition = Math.Clamp(
            project.CurrentPosition, 0, duration);

        project.SelectionStart = Math.Clamp(
            project.SelectionStart, 0, duration);

        project.SelectionEnd = Math.Clamp(
            project.SelectionEnd, project.SelectionStart, duration);

        return checked(project.FrameCount * project.Channels * sizeof(float));
    }
}
