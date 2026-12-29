namespace Catbird.Models.Audio;

public sealed class AudioDeviceInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    public required AudioHostType Host { get; init; }
    public required AudioDeviceType DeviceType { get; init; }

    public int? DeviceNumber { get; init; }
    public bool IsDefault { get; init; }

    public bool IsLoopback => DeviceType == AudioDeviceType.Loopback;
    public bool IsInput => DeviceType == AudioDeviceType.Input;

    public bool IsOutput => DeviceType == AudioDeviceType.Output;

    public string DisplayName => IsLoopback ? $"{Name} (Loopback)" : Name;

    public override string ToString()
    {
        return DisplayName;
    }
}