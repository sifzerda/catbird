namespace Catbird.Models;

public sealed class CatbirdProject
{
    public int Version { get; set; } = 1;

    public string Application { get; set; } = "Catbird";

    public string Name { get; set; } = "Untitled";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset SavedAt { get; set; }

    public int SampleRate { get; set; }

    public int Channels { get; set; }

    public int BitsPerSample { get; set; }

    public long FrameCount { get; set; }

    public double CurrentPosition { get; set; }

    public double SelectionStart { get; set; }

    public double SelectionEnd { get; set; }

    public double ZoomLevel { get; set; } = 1.0;

    public double ScrollPosition { get; set; }

    public static CatbirdProject FromSession(RecordingSession session)
    {
        return new CatbirdProject
        {
            Name = session.Name,

            CreatedAt = session.CreatedAt,
            SavedAt = DateTimeOffset.UtcNow,

            SampleRate = session.SampleRate,
            Channels = session.Channels,
            BitsPerSample = session.BitsPerSample,
            FrameCount = session.FrameCount,

            CurrentPosition = session.CurrentPosition.TotalSeconds,
            SelectionStart = session.SelectionStart.TotalSeconds,
            SelectionEnd = session.SelectionEnd.TotalSeconds,

            ZoomLevel = session.ZoomLevel,
            ScrollPosition = session.ScrollPosition
        };
    }
}