using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class AudioFileReader : IDisposable
{
    private readonly FileStream stream;

    private bool disposed;

    public AudioFormat Format { get; }

    public long FileSize => stream.Length;

    public long FrameCount => Format.GetFramesFromBytes(FileSize);

    public TimeSpan Duration => Format.GetDuration(FrameCount);

    public long IncompleteBytes => FileSize % Format.BytesPerFrame;

    public AudioFileReader(string filePath, AudioFormat format)
    {
        Format = format;

        stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            65536,
            FileOptions.RandomAccess);
    }

    // Read audio frames at a specific position

    public int ReadFrames(long startFrame, Span<float> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (startFrame < 0)
            throw new ArgumentOutOfRangeException(nameof(startFrame));

        if (destination.Length % Format.Channels != 0)
            throw new ArgumentException("Destination must contain complete frames.");

        long availableFrames = FrameCount - startFrame;

        if (availableFrames <= 0 || destination.IsEmpty)
            return 0;

        int requestedFrames = destination.Length / Format.Channels;

        int framesToRead = (int)Math.Min(availableFrames, requestedFrames);

        int samplesToRead = framesToRead * Format.Channels;

        Span<byte> bytes = MemoryMarshal.AsBytes(destination[..samplesToRead]);

        stream.Position = Format.GetByteOffset(startFrame);

        stream.ReadExactly(bytes);

        return framesToRead;
    }

    // Read audio starting at a particular timestamp

    public int ReadAtTime(TimeSpan position, Span<float> destination)
    {
        long startFrame = Format.GetFrameCount(position);

        return ReadFrames(startFrame, destination);
    }

    // Release file handle

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        stream.Dispose();
    }
}