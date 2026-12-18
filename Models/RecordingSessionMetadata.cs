namespace Catbird.Models;

public sealed class RecordingSessionMetadata
{
    public int Version { get; set; } = 1;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "Untitled";

    public string? ProjectPath { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.UtcNow;

    public int SampleRate { get; set; } = 48000;

    public int Channels { get; set; } = 2;

    public int BitsPerSample { get; set; } = 32;

    public long FrameCount { get; set; }

    public bool HasUnsavedChanges { get; set; }

    public bool IsOpen { get; set; } = true;

    public bool WasRecording { get; set; }

    public double CursorPosition { get; set; }

    public double SelectionStart { get; set; }

    public double SelectionEnd { get; set; }

    public double ZoomLevel { get; set; } = 1.0;

    public double ScrollPosition { get; set; }
}