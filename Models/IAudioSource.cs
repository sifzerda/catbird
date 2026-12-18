namespace Catbird.Models;

public interface IAudioSource : IDisposable
{
    int SampleRate { get; }

    int Channels { get; }

    long FrameCount { get; }

    double DurationSeconds { get; }

    TimeSpan Duration { get; }

    int ReadFrames(long startFrame, Span<float> destination);
}