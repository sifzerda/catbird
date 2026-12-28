namespace Catbird.Models.Audio;

public sealed class RecordingStatistics
{
    public long FramesWritten { get; init; }

    public long BytesWritten { get; init; }

    public long WriteOperations { get; init; }

    public long SlowWrites { get; init; }

    public double AverageWriteMilliseconds { get; init; }

    public double MaximumWriteMilliseconds { get; init; }

    public TimeSpan Duration { get; init; }

    public double DataRateBytesPerSecond { get; init; }

    public double SizeMiB => BytesWritten / (1024.0 * 1024.0);

    public double SizeGiB => BytesWritten / (1024.0 * 1024.0 * 1024.0);

    public double DataRateKiB => DataRateBytesPerSecond / 1024.0;
}