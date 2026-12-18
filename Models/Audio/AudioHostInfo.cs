namespace Catbird.Models.Audio;

public sealed class AudioHostInfo
{
    public required AudioHostType Type { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public bool SupportsLoopback { get; init; }

    public bool IsAvailable { get; init; }

    public override string ToString()
    {
        return Name;
    }
}