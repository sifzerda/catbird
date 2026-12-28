using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

// All ranges refer to the containing session's PCM. Project import assigns a new session ID.
internal static class EditStore
{
    private const int Limit = 16 * 1024 * 1024;
    private sealed record Part(long Offset, long Length, double Gain);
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
        int remaining = 150000;

        void Add(AudioEditSnapshot snapshot, string label, DateTimeOffset created)
        {
            if (history.IsSaved(snapshot)) saved = revisions.Count;
            if ((remaining -= snapshot.Timeline.SegmentCount) < 0 || label.Length > 4096)
                throw new InvalidDataException("Editing history exceeds the storage limit.");

            var parts = snapshot.Timeline.Segments.Select(s =>
            {
                if (s.SourceId != session.Id || s.EndFrame > state.OriginalFrameCount)
                    throw new InvalidDataException("Invalid recording source.");
                return new Part(s.StartFrame, s.FrameCount, s.Gain);
            }).ToArray();

            revisions.Add(new(ReferenceEquals(snapshot.Timeline, state.OriginalTimeline),
                parts, snapshot.Selection.StartFrame, snapshot.Selection.EndFrame,
                snapshot.CursorFrame, label, created));
        }

        Add(entries.Count == 0 ? history.Current : entries[0].Before, "", default);
        foreach (var entry in entries) Add(entry.After, entry.Description, entry.CreatedAt);

        var document = new Document(1, state.OriginalFrameCount, state.SampleRate, state.Channels,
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
                if (doc.Version != 1)
                    throw new NotSupportedException("Unsupported Catbird history version.");
                Restore(doc, state);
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

    private static void Restore(Document doc, SessionEditState state)
    {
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
                    p.Offset > doc.Frames - p.Length || !double.IsFinite(p.Gain) || p.Gain < 0)
                    throw new InvalidDataException("Invalid audio range or gain.");
                return new AudioSegment(state.SessionId, p.Offset, p.Length, p.Gain);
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
