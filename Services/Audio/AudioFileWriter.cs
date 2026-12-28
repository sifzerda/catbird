using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class AudioFileWriter : IDisposable
{
    private readonly FileStream stream;
    public RecordingDiagnosticsService Diagnostics { get; } = new();

    private readonly Stopwatch checkpointTimer = Stopwatch.StartNew();

    private static readonly TimeSpan CheckpointInterval = TimeSpan.FromSeconds(5);

    private bool disposed;

    private long checkpointFrames;

    private long checkpointCount;

    public long CheckpointFrames => Interlocked.Read(ref checkpointFrames);

    public long CheckpointCount => Interlocked.Read(ref checkpointCount);

    public AudioFormat Format { get; }

    public long FramesWritten { get; private set; }

    public long BytesWritten => Format.GetByteOffset(FramesWritten);

    public TimeSpan Duration => Format.GetDuration(FramesWritten);

    public AudioFileWriter(string filePath, AudioFormat format)
    {
        Format = format;

        string? directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        stream = new FileStream(
            filePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            65536,
            FileOptions.SequentialScan);
    }

    // Write interleaved audio samples and measure performance

    public void Write(ReadOnlySpan<float> samples)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (samples.IsEmpty)
            return;

        if (samples.Length % Format.Channels != 0)
            throw new ArgumentException("Incomplete audio frame.", nameof(samples));

        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(samples);

        long startTimestamp = Stopwatch.GetTimestamp();

        stream.Write(bytes);

        FramesWritten += samples.Length / Format.Channels;

        // Periodically flush audio to disk

        if (checkpointTimer.Elapsed >= CheckpointInterval)
        {
            Flush(true);
        }

        long elapsedTicks = Stopwatch.GetTimestamp() - startTimestamp;

        Diagnostics.RegisterWrite(
            elapsedTicks, FramesWritten, BytesWritten);
    }

    // Flush buffered audio and publish completed checkpoints

    public void Flush(bool flushToDisk = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        stream.Flush(flushToDisk);

        if (!flushToDisk)
            return;

        Interlocked.Exchange(ref checkpointFrames, FramesWritten);

        Interlocked.Increment(ref checkpointCount);

        checkpointTimer.Restart();
    }

    // Finalise recording and publish the last checkpoint

    public void Dispose()
    {
        if (disposed)
            return;

        try
        {
            Flush(true);
        }
        finally
        {
            disposed = true;

            stream.Dispose();
        }
    }
}