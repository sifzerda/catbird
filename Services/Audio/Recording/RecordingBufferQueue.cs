using System.Buffers;
using System.Threading.Channels;

namespace Catbird.Services.Audio.Recording;

public sealed class RecordingBufferQueue
{
    public const int Capacity = 256;

    private readonly Channel<RecordingBuffer> channel;

    private int maximumQueuedBuffers;

    private long overflowCount;

    public int QueuedBuffers => channel.Reader.Count;

    public int MaximumQueuedBuffers => Volatile.Read(ref maximumQueuedBuffers);

    public long OverflowCount => Interlocked.Read(ref overflowCount);

    public double QueueUsage => (double)QueuedBuffers / Capacity;

    public double MaximumQueueUsage => (double)MaximumQueuedBuffers / Capacity;

    public RecordingBufferQueue()
    {
        channel = Channel.CreateBounded<RecordingBuffer>(
            new BoundedChannelOptions(Capacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
                AllowSynchronousContinuations = false
            });
    }

    // Copy incoming audio into reusable memory

    public bool TryEnqueue(ReadOnlySpan<byte> samples)
    {
        if (samples.IsEmpty)
            return true;

        byte[] rented = ArrayPool<byte>.Shared.Rent(samples.Length);

        samples.CopyTo(rented.AsSpan(0, samples.Length));

        var buffer = new RecordingBuffer(rented, samples.Length);

        if (!channel.Writer.TryWrite(buffer))
        {
            ArrayPool<byte>.Shared.Return(rented);

            Interlocked.Increment(ref overflowCount);

            return false;
        }

        UpdateMaximumUsage(QueuedBuffers);

        return true;
    }

    // Track maximum observed queue depth

    private void UpdateMaximumUsage(int current)
    {
        int previous = Volatile.Read(ref maximumQueuedBuffers);

        while (current > previous)
        {
            int result = Interlocked.CompareExchange(ref maximumQueuedBuffers, current, previous);

            if (result == previous)
                return;

            previous = result;
        }
    }

    // Retrieve queued recording buffers

    public IAsyncEnumerable<RecordingBuffer> ReadAllAsync()
    {
        return channel.Reader.ReadAllAsync();
    }

    // Signal that no more audio will arrive

    public void Complete()
    {
        channel.Writer.TryComplete();
    }

    // Release any remaining buffers after an interruption

    public void ReleaseRemaining()
    {
        while (channel.Reader.TryRead(out var buffer))
            buffer.Release();
    }
}

// A rented audio buffer owned by the recording queue

public readonly record struct RecordingBuffer(byte[] Data, int Length)
{
    public ReadOnlyMemory<byte> Memory => Data.AsMemory(0, Length);

    public void Release()
    {
        ArrayPool<byte>.Shared.Return(Data);
    }
}