using System.Diagnostics;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Recording;

namespace Catbird.Services.Audio;

public sealed class RecordingDiagnosticsService
{
    private RecordingBufferQueue? recordingQueue;

    private RecordingContinuityMonitor? continuityMonitor;

    public RecordingBufferQueue? RecordingQueue => Volatile.Read(ref recordingQueue);

    public RecordingContinuityMonitor? ContinuityMonitor => Volatile.Read(ref continuityMonitor);

    // Attach recording health diagnostics

    public void AttachRecordingHealth(
        RecordingBufferQueue queue,
        RecordingContinuityMonitor? monitor = null)
    {
        Volatile.Write(ref continuityMonitor, monitor);
        Volatile.Write(ref recordingQueue, queue);
    }
    private const double SlowWriteThresholdMs = 50;

    private readonly object sync = new();

    private long writeOperations;
    private long slowWrites;

    private long totalWriteTicks;
    private long maximumWriteTicks;

    private long framesWritten;
    private long bytesWritten;

    // Record a completed disk write

    public void RegisterWrite(
        long elapsedTicks,
        long frames,
        long bytes)
    {
        lock (sync)
        {
            writeOperations++;

            framesWritten = frames;
            bytesWritten = bytes;

            totalWriteTicks += elapsedTicks;

            maximumWriteTicks = Math.Max(
                maximumWriteTicks, elapsedTicks);

            double milliseconds =
                elapsedTicks * 1000.0 / Stopwatch.Frequency;

            if (milliseconds >= SlowWriteThresholdMs)
                slowWrites++;
        }
    }

    // Retrieve a consistent statistics snapshot

    public RecordingStatistics GetStatistics(int sampleRate)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        lock (sync)
        {
            double seconds = (double)framesWritten / sampleRate;

            double averageMilliseconds = writeOperations > 0
                ? totalWriteTicks * 1000.0 /
                  Stopwatch.Frequency / writeOperations
                : 0;

            double maximumMilliseconds =
                maximumWriteTicks * 1000.0 / Stopwatch.Frequency;

            return new RecordingStatistics
            {
                FramesWritten = framesWritten,
                BytesWritten = bytesWritten,
                WriteOperations = writeOperations,
                SlowWrites = slowWrites,

                Duration = TimeSpan.FromSeconds(seconds),

                AverageWriteMilliseconds = averageMilliseconds,

                MaximumWriteMilliseconds = maximumMilliseconds,

                DataRateBytesPerSecond = seconds > 0
                    ? bytesWritten / seconds
                    : 0
            };
        }
    }

    // Reset statistics

    public void Reset()
    {
        lock (sync)
        {
            writeOperations = 0;
            slowWrites = 0;

            totalWriteTicks = 0;
            maximumWriteTicks = 0;

            framesWritten = 0;
            bytesWritten = 0;
        }
    }
}