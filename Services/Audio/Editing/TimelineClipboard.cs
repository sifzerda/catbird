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
        long frames = ClipResampler.Length(clip.TotalFrames, clip.SampleRate, state.SampleRate);
        var before = state.Timeline;
        var target = range.IsEmpty ? new AudioEditRange(cursor, cursor) : range;
        Guid id = Guid.NewGuid();
        var part = AudioTimeline.FromRecording(id, frames, state.SampleRate, state.Channels);
        var next = before.Replace(target, part);
        var selected = new AudioEditRange(target.StartFrame, checked(target.StartFrame + frames));
        string output = Path.Combine(destination.SessionDirectory, ClipFiles.Name(id));
        string sourcePath = source.AudioPath;
        Guid sourceId = source.Id;
        if (File.Exists(output)) throw new IOException("Clip file already exists.");
        try
        {
            await Task.Run(() => ClipFiles.Render(clip, sourceId, sourcePath, output, state.Channels, state.SampleRate, token), token);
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

    public static bool IsBlank(RecordingSession session) =>
        session.FrameCount == 0 && !session.IsRecording && !session.IsDemo && !session.RequiresRecovery &&
        string.IsNullOrEmpty(session.ProjectPath) && !File.Exists(session.AudioPath) &&
        !File.Exists(session.EditsPath) && !File.Exists(session.EditsPath + ".bak") &&
        !File.Exists(session.EditsPath + ".tmp") && !File.Exists(session.PeaksPath);

    public async Task PasteIntoBlankAsync(RecordingSession source, RecordingSession destination,
        CancellationToken token = default)
    {
        var clip = content ?? throw new InvalidOperationException("Copy audio first.");
        if (owner != source.Id || destination.Id == source.Id || !IsBlank(destination) ||
            source.IsRecording || source.RequiresRecovery || source.SampleRate != clip.SampleRate ||
            source.Channels != clip.Channels || source.BitsPerSample != 32)
            throw new InvalidOperationException("The recording has changed. Choose a new blank tab.");

        string temp = Path.Combine(destination.SessionDirectory, ClipFiles.Name(Guid.NewGuid()));
        string input = source.AudioPath;
        Guid id = source.Id;
        try
        {
            await Task.Run(() => ClipFiles.Render(clip, id, input, temp, clip.Channels, clip.SampleRate, token), token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(content, clip) || !IsBlank(destination))
                throw new InvalidOperationException("The destination or clipboard changed.");
            File.Move(temp, destination.AudioPath);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }

        destination.SampleRate = clip.SampleRate;
        destination.Channels = clip.Channels;
        destination.BitsPerSample = 32;
        destination.FrameCount = clip.TotalFrames;
        destination.HasUnsavedChanges = true;
        destination.CurrentPosition = destination.SelectionStart = TimeSpan.Zero;
        destination.SelectionEnd = clip.Duration;
        destination.ScrollPosition = 0;
        destination.ZoomLevel = 1;

        // The new PCM is the permanent source. Undo hides it without destroying redo.
        var state = new SessionEditState(destination.Id, clip.TotalFrames, clip.SampleRate, clip.Channels);
        var empty = AudioEditSnapshot.Create(AudioTimeline.Empty(clip.SampleRate, clip.Channels));
        state.History.Restore(new List<AudioEditHistoryEntry>(), empty, 0, empty.RevisionId);
        state.ApplyEdit("Paste into new recording", state.OriginalTimeline, AudioEditRange.Full(clip.TotalFrames), 0);
        EditStore.Save(destination, state);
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

    // Keep a slice of the timeline without replacing the clipboard or rewriting PCM.
    public static bool TrimToSelection(SessionEditState state, AudioEditRange range, long cursor)
    {
        var source = state.Timeline;
        source.ValidateRange(range);
        if (range.IsEmpty || range.FrameCount == source.TotalFrames) return false;
        var next = source.Slice(range);
        Commit(state, range, cursor, next, new AudioEditRange(0, 0), 0, "Trim to Selection");
        return true;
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
