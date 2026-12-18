namespace Catbird.Models.Audio;

public sealed record RecordingFormat(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    bool IsFloat)
{
    public string SampleRateText => $"{SampleRate:N0} Hz";

    public string ChannelText => Channels switch
    {
        1 => "Mono",
        2 => "Stereo",
        _ => $"{Channels} channels"
    };

    public string BitDepthText => IsFloat
        ? $"{BitsPerSample}-bit Float"
        : $"{BitsPerSample}-bit";

    public string Description => $"{SampleRateText} · {BitDepthText} · {ChannelText}";

    public override string ToString()
    {
        return Description;
    }
}