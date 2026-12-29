using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

// An omitted asset identifies the original PCM. Pasted assets belong to this session.
internal static class EditStore
{
    private const int Limit = 16 * 1024 * 1024;
    private sealed record Part(long Offset, long Length, double Gain,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? Asset = null);
    private sealed record Revision(bool Original, Part[] Parts, long Start, long End,
        long Cursor, string Label, DateTimeOffset Created);
    private sealed record Document(int Version, long Frames, int Rate, int Channels,
        int Position, int Saved, Revision[] States);

    private static readonly JsonSerializerOptions Options = new()
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static void Save(RecordingSession session, SessionEditState state)
    {
        var history = state.History;
        var entries = history.GetEntries();
        var revisions = new List<Revision>();
        int saved = -1;
        var assets = new Dictionary<Guid, long>();
        int remaining = 150000;

        void Add(AudioEditSnapshot snapshot, string label, DateTimeOffset created)
        {
            if (history.IsSaved(snapshot)) saved = revisions.Count;
            if ((remaining -= snapshot.Timeline.SegmentCount) < 0 || label.Length > 4096)
                throw new InvalidDataException("Editing history exceeds the storage limit.");

            var parts = snapshot.Timeline.Segments.Select(s =>
            {
                Guid? asset = s.SourceId == session.Id ? null : s.SourceId;
                long limit = asset.HasValue ? AssetFrames(session, asset.Value, assets) : state.OriginalFrameCount;
                if (s.EndFrame > limit) throw new InvalidDataException("Invalid audio range.");
                return new Part(s.StartFrame, s.FrameCount, s.Gain, asset);
            }).ToArray();

            revisions.Add(new(ReferenceEquals(snapshot.Timeline, state.OriginalTimeline),
                parts, snapshot.Selection.StartFrame, snapshot.Selection.EndFrame,
                snapshot.CursorFrame, label, created));
        }

        Add(entries.Count == 0 ? history.Current : entries[0].Before, "", default);
        foreach (var entry in entries) Add(entry.After, entry.Description, entry.CreatedAt);

        var document = new Document(assets.Count == 0 ? 1 : 2, state.OriginalFrameCount, state.SampleRate, state.Channels,
            history.UndoCount, saved, revisions.ToArray());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, Options);
        if (bytes.Length > Limit) throw new InvalidDataException("Editing history exceeds 16 MiB.");
        Commit(session.EditsPath, bytes, true);
    }

    private static void Commit(string path, byte[] bytes, bool backup)
    {
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temp, path, backup ? path + ".bak" : null);
        else File.Move(temp, path);
    }

    internal static string? Load(RecordingSession session, SessionEditState state)
    {
        string path = session.EditsPath;
        string? error = null;
        foreach (var candidate in new[] { path, path + ".bak", path + ".tmp" })
        {
            byte[] bytes;
            try
            {
                using var stream = File.OpenRead(candidate);
                if (stream.Length is <= 0 or > Limit)
                    throw new InvalidDataException("Invalid history size.");
                bytes = new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytes);
                var doc = JsonSerializer.Deserialize<Document>(bytes, Options)
                    ?? throw new InvalidDataException("Missing history.");
                if (doc.Version is not (1 or 2))
                    throw new NotSupportedException("Unsupported Catbird history version.");
                Restore(session, doc, state);
            }
            catch (FileNotFoundException) { continue; }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or
                ArgumentException or OverflowException or EndOfStreamException)
            {
                error ??= ex.Message;
                continue;
            }

            if (candidate == path) return null;
            Commit(path, bytes, false);
            return $"Recovered editing history from {Path.GetFileName(candidate)}.";
        }

        if (error != null)
            throw new InvalidDataException($"Cannot restore editing history. Files retained. {error}");
        return null;
    }

    private static long AssetFrames(RecordingSession session, Guid id, Dictionary<Guid, long> cache)
    {
        if (id == Guid.Empty || id == session.Id) throw new InvalidDataException("Invalid clip ID.");
        if (cache.TryGetValue(id, out var count)) return count;
        var info = new FileInfo(Path.Combine(session.SessionDirectory, ClipFiles.Name(id)));
        int stride = session.Channels * sizeof(float);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            info.Length == 0 || info.Length % stride != 0)
            throw new IOException($"Missing or incomplete pasted audio file {info.Name}.");
        return cache[id] = info.Length / stride;
    }

    internal static IEnumerable<string> ReferencedClips(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > Limit) throw new InvalidDataException("Oversized editing history.");
        var doc = JsonSerializer.Deserialize<Document>(file, Options);
        if (doc == null || doc.Version is not (1 or 2)) throw new InvalidDataException("Invalid editing data.");
        return doc.States.SelectMany(r => r.Parts).Where(p => p.Asset.HasValue)
            .Select(p => ClipFiles.Name(p.Asset.GetValueOrDefault())).Distinct().ToArray();
    }

    private static void Restore(RecordingSession session, Document doc, SessionEditState state)
    {
        var assets = new Dictionary<Guid, long>();
        if (doc.Frames != state.OriginalFrameCount || doc.Rate != state.SampleRate ||
            doc.Channels != state.Channels || doc.States.Length is < 1 or > 101 ||
            doc.Position < 0 || doc.Position >= doc.States.Length ||
            doc.Saved < -1 || doc.Saved >= doc.States.Length)
            throw new InvalidDataException("History does not match this recording.");

        var snapshots = new List<AudioEditSnapshot>();
        var entries = new List<AudioEditHistoryEntry>();
        int remaining = 150000;
        foreach (var r in doc.States)
        {
            if (r == null || (remaining -= r.Parts.Length) < 0 || r.Label.Length > 4096 ||
                (snapshots.Count > 0 && string.IsNullOrWhiteSpace(r.Label)))
                throw new InvalidDataException("Invalid editing revision.");

            var parts = r.Parts.Select(p =>
            {
                if (p == null || p.Offset < 0 || p.Length <= 0 ||
                    (doc.Version == 1 && p.Asset.HasValue) || !double.IsFinite(p.Gain) || p.Gain < 0)
                    throw new InvalidDataException("Invalid audio range or gain.");
                long limit = p.Asset is Guid id ? AssetFrames(session, id, assets) : doc.Frames;
                if (p.Offset > limit - p.Length) throw new InvalidDataException("Audio range exceeds source.");
                return new AudioSegment(p.Asset ?? state.SessionId, p.Offset, p.Length, p.Gain);
            }).ToArray();

            var timeline = new AudioTimeline(doc.Rate, doc.Channels, parts);
            if (r.Original)
            {
                if (!timeline.Segments.SequenceEqual(state.OriginalTimeline.Segments))
                    throw new InvalidDataException("Invalid original revision.");
                timeline = state.OriginalTimeline;
            }
            _ = timeline.Duration;
            var snapshot = new AudioEditSnapshot(timeline, new AudioEditRange(r.Start, r.End), r.Cursor);
            if (snapshots.Count > 0) entries.Add(new(r.Label, snapshots[^1], snapshot, r.Created));
            snapshots.Add(snapshot);
        }
        state.History.Restore(entries, snapshots[doc.Position], doc.Position,
            doc.Saved < 0 ? Guid.Empty : snapshots[doc.Saved].RevisionId);
    }
}
