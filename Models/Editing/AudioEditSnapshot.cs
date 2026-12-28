namespace Catbird.Models.Editing;

public sealed record AudioEditSnapshot
{
    public AudioTimeline Timeline { get; }

    public AudioEditRange Selection { get; }

    public long CursorFrame { get; }

    public Guid RevisionId { get; private init; }

    internal AudioEditSnapshot WithView(AudioEditRange selection, long cursor) =>
        new AudioEditSnapshot(Timeline, selection, cursor) { RevisionId = this.RevisionId };

    public AudioEditSnapshot(AudioTimeline timeline, AudioEditRange selection, long cursorFrame)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        timeline.ValidateRange(selection);

        if (cursorFrame < 0 || cursorFrame > timeline.TotalFrames)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cursorFrame));
        }

        Timeline = timeline;

        Selection = selection;

        CursorFrame = cursorFrame;

        RevisionId = Guid.NewGuid();
    }

    public static AudioEditSnapshot Create(AudioTimeline timeline)
    {
        return new AudioEditSnapshot(timeline, new AudioEditRange(0, 0), 0);
    }
}
