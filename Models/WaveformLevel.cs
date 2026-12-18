namespace Catbird.Models;

public sealed class WaveformLevel
{
    public int FramesPerPeak { get; }

    public long PeakCount { get; }

    public long FileOffset { get; }

    public long ByteSize => checked(PeakCount * WaveformPeak.ByteSize);

    public WaveformLevel(
        int framesPerPeak,
        long peakCount,
        long fileOffset)
    {
        FramesPerPeak = framesPerPeak;
        PeakCount = peakCount;
        FileOffset = fileOffset;
    }
}