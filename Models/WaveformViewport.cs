namespace Catbird.Models;

public sealed class WaveformViewport
{
    public float[] LeftChannel { get; }

    public float[] RightChannel { get; }

    public long FirstFrame { get; }

    public long TotalFrames { get; }

    public int SampleRate { get; }

    public int FramesPerPeak { get; }

    public bool IsRawAudio => FramesPerPeak == 1;

    public int Count => IsRawAudio
        ? LeftChannel.Length
        : LeftChannel.Length / 2;

    public WaveformViewport(
        float[] leftChannel,
        float[] rightChannel,
        long firstFrame,
        long totalFrames,
        int sampleRate,
        int framesPerPeak)
    {
        LeftChannel = leftChannel;
        RightChannel = rightChannel;

        FirstFrame = firstFrame;
        TotalFrames = totalFrames;

        SampleRate = sampleRate;
        FramesPerPeak = framesPerPeak;
    }
}