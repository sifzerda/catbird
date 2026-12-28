namespace Catbird.Services.Audio;

public sealed class LiveWaveformBuffer
{
    public const int PeaksPerSecond = 200;

    public const int VisibleSeconds = 10;

    public const int Capacity = PeaksPerSecond * VisibleSeconds;

    private readonly object sync = new();

    private readonly LivePeak[] peaks = new LivePeak[Capacity];

    private int writeIndex;
    private int count;

    private int sampleRate;
    private int accumulatedFrames;

    private long totalFrames;

    private float leftMin;
    private float leftMax;

    private float rightMin;
    private float rightMax;

    // Reset before a new recording

    public void Reset(int recordingSampleRate)
    {
        if (recordingSampleRate < PeaksPerSecond)
            throw new ArgumentOutOfRangeException(
                nameof(recordingSampleRate));

        lock (sync)
        {
            sampleRate = recordingSampleRate;

            writeIndex = 0;
            count = 0;

            totalFrames = 0;
            accumulatedFrames = 0;

            ResetPeak();
        }
    }

    // Process incoming interleaved audio

    public void Process(ReadOnlySpan<float> samples, int channels)
    {
        if (samples.IsEmpty || channels is not (1 or 2))
            return;

        lock (sync)
        {
            if (sampleRate <= 0)
                return;

            for (int i = 0; i + channels <= samples.Length; i += channels)
            {
                float left = samples[i];

                float right = channels == 2
                    ? samples[i + 1]
                    : left;

                if (!float.IsFinite(left))
                    left = 0;

                if (!float.IsFinite(right))
                    right = 0;

                leftMin = Math.Min(leftMin, left);
                leftMax = Math.Max(leftMax, left);

                rightMin = Math.Min(rightMin, right);
                rightMax = Math.Max(rightMax, right);

                totalFrames++;

                accumulatedFrames += PeaksPerSecond;

                if (accumulatedFrames >= sampleRate)
                {
                    StorePeak();

                    accumulatedFrames -= sampleRate;
                }
            }
        }
    }

    // Store a completed peak in the circular buffer

    private void StorePeak()
    {
        peaks[writeIndex] = new LivePeak(
            leftMin,
            leftMax,
            rightMin,
            rightMax);

        writeIndex = (writeIndex + 1) % Capacity;

        if (count < Capacity)
            count++;

        ResetPeak();
    }

    private void ResetPeak()
    {
        leftMin = float.PositiveInfinity;
        leftMax = float.NegativeInfinity;

        rightMin = float.PositiveInfinity;
        rightMax = float.NegativeInfinity;
    }

    // Copy the visible peaks into a reusable display buffer

    public int CopyTo(LivePeak[] destination, out double duration)
    {
        if (destination.Length < Capacity)
            throw new ArgumentException(
                "The destination buffer is too small.",
                nameof(destination));

        lock (sync)
        {
            duration = sampleRate > 0
                ? (double)totalFrames / sampleRate
                : 0;

            int start = (writeIndex - count + Capacity) % Capacity;

            int firstLength = Math.Min(count, Capacity - start);

            Array.Copy(peaks, start, destination, 0, firstLength);

            if (firstLength < count)
            {
                Array.Copy(peaks, 0, destination, firstLength, count - firstLength);
            }

            return count;
        }
    }
}

// Minimum and maximum amplitudes for both channels

public readonly record struct LivePeak(
    float LeftMinimum,
    float LeftMaximum,
    float RightMinimum,
    float RightMaximum);