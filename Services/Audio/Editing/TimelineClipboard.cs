using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

// Retain only immutable segment references. The session owns the underlying PCM.
public sealed class TimelineClipboard
{
    private AudioTimeline? content;
    private AudioTimeline? original;
    private Guid owner;

    public Guid SourceSessionId => owner;
    public bool HasContent => content != null;

    public async Task PasteFromAsync(RecordingSession source, RecordingSession destination,
        SessionEditState state, AudioEditRange range, long cursor, CancellationToken token = default)
    {
        var clip = content ?? throw new InvalidOperationException("Copy audio first.");
        if (source.Id != owner || destination.Id != state.SessionId || source.Id == destination.Id ||
            source.IsRecording || destination.IsRecording || destination.RequiresRecovery ||
            source.RequiresRecovery || source.Channels != clip.Channels ||
            destination.Channels != state.Channels || destination.SampleRate != state.SampleRate ||
            source.SampleRate != clip.SampleRate || source.BitsPerSample != 32 || destination.BitsPerSample != 32)
            throw new InvalidOperationException("The source or destination session has changed.");
        if (state.SampleRate != clip.SampleRate)
            throw new InvalidOperationException($"Sample rates must match. The clip is {clip.SampleRate:N0} Hz and the destination is {state.SampleRate:N0} Hz.");

        var before = state.Timeline;
        var target = range.IsEmpty ? new AudioEditRange(cursor, cursor) : range;
        Guid id = Guid.NewGuid();
        var part = AudioTimeline.FromRecording(id, clip.TotalFrames, state.SampleRate, state.Channels);
        var next = before.Replace(target, part);
        var selected = new AudioEditRange(target.StartFrame, checked(target.StartFrame + clip.TotalFrames));
        string output = Path.Combine(destination.SessionDirectory, ClipFiles.Name(id));
        string sourcePath = source.AudioPath;
        Guid sourceId = source.Id;
        if (File.Exists(output)) throw new IOException("Clip file already exists.");
        try
        {
            await Task.Run(() => ClipFiles.Render(clip, sourceId, sourcePath, output, state.Channels, token), token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(clip, content) || !ReferenceEquals(before, state.Timeline))
                throw new InvalidOperationException("The clipboard or destination changed during paste.");
            Commit(state, range, cursor, next, selected, target.StartFrame, "Paste from recording");
        }
        finally
        {
            if (ReferenceEquals(state.Timeline, before) && File.Exists(output)) File.Delete(output);
        }
    }

    public long FrameCount => content?.TotalFrames ?? 0;

    public bool CanPaste(SessionEditState state) =>
        content != null && owner == state.SessionId && ReferenceEquals(original, state.OriginalTimeline);

    public void Release(Guid sessionId)
    {
        if (sessionId != owner) return;
        content = original = null;
        owner = Guid.Empty;
    }

    public void Copy(SessionEditState state, AudioEditRange range)
    {
        if (range.IsEmpty) throw new InvalidOperationException("Select audio first.");
        Store(state, state.Timeline.Slice(range));
    }

    private void Store(SessionEditState state, AudioTimeline clip)
    {
        content = clip;
        owner = state.SessionId;
        original = state.OriginalTimeline;
    }

    public void Remove(SessionEditState state, AudioEditRange range, long cursor, bool cut)
    {
        if (range.IsEmpty) throw new InvalidOperationException("Select audio first.");
        var source = state.Timeline;
        var clip = cut ? source.Slice(range) : null;
        var next = source.Replace(range, AudioTimeline.Empty(state.SampleRate, state.Channels));
        var point = new AudioEditRange(range.StartFrame, range.StartFrame);
        Commit(state, range, cursor, next, point, range.StartFrame, cut ? "Cut" : "Delete");
        if (clip != null) Store(state, clip);
    }

    public void Paste(SessionEditState state, AudioEditRange range, long cursor)
    {
        if (!CanPaste(state) || content == null)
            throw new InvalidOperationException("Paste into the recording you copied from.");
        var target = range.IsEmpty ? new AudioEditRange(cursor, cursor) : range;
        long end = checked(target.StartFrame + content.TotalFrames);
        var next = state.Timeline.Replace(target, content);
        Commit(state, range, cursor, next, new AudioEditRange(target.StartFrame, end),
            target.StartFrame, "Paste");
    }

    private static void Commit(SessionEditState state, AudioEditRange before, long cursor,
        AudioTimeline next, AudioEditRange after, long position, string label)
    {
        // Check the retained branch before changing history or clipboard.
        long references = next.SegmentCount;
        var entries = state.History.GetEntries();
        int first = Math.Max(0, state.UndoCount + 1 - AudioEditHistory.DefaultMaximumHistory);
        for (int i = first; i < state.UndoCount; i++)
            references += entries[i].Before.Timeline.SegmentCount;
        references += state.Timeline.SegmentCount;
        if (references > 150000)
            throw new InvalidOperationException("This edit exceeds the session history storage limit.");
        _ = next.Duration;
        state.History.CaptureView(before, cursor);
        state.ApplyEdit(label, next, after, position);
    }
}
