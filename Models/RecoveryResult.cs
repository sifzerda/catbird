namespace Catbird.Models;

public sealed class RecoveryResult
{
    public Guid SessionId { get; init; }

    public string RecordingName { get; init; } = string.Empty;

    public bool Recovered { get; init; }

    public bool RequiresAttention { get; init; }

    public long PreviousFrameCount { get; init; }

    public long RecoveredFrameCount { get; init; }

    public long IncompleteBytes { get; init; }

    public TimeSpan RecoveredDuration { get; init; }

    public string Message { get; init; } = string.Empty;
}