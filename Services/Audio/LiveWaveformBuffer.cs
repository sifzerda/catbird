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

    // Generate waveform peaks and recording meter measurements
    // in a single pass through the incoming audio samples

    public (float Left, float Right) Process(
        ReadOnlySpan<float> samples,
        int channels)
    {
        if (channels is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(channels));

        if (samples.Length % channels != 0)
            throw new ArgumentException(
                "Incomplete audio frame.", nameof(samples));

        if (samples.IsEmpty)
            return (0, 0);

        float leftPeak = 0;
        float rightPeak = 0;

        lock (sync)
        {
            if (sampleRate <= 0)
                throw new InvalidOperationException(
                    "The live waveform has not been initialised.");

            int offset = 0;
            while (offset < samples.Length)
            {
                // Keep the fractional phase between blocks (e.g. 221 then 220 at 44.1 kHz).
                int untilPeak = 1 + (sampleRate - accumulatedFrames - 1) / PeaksPerSecond;
                int frames = Math.Min(untilPeak, (samples.Length - offset) / channels);
                int end = offset + frames * channels;
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                float rightLo = float.PositiveInfinity, rightHi = float.NegativeInfinity;

                if (channels == 1)
                {
                    for (; offset < end; offset++)
                    {
                        float value = samples[offset];
                        if (!float.IsFinite(value)) value = 0;
                        lo = Math.Min(lo, value);
                        hi = Math.Max(hi, value);
                    }
                    rightLo = lo;
                    rightHi = hi;
                }
                else
                {
                    for (; offset < end; offset += 2)
                    {
                        float left = samples[offset], right = samples[offset + 1];
                        if (!float.IsFinite(left)) left = 0;
                        if (!float.IsFinite(right)) right = 0;
                        lo = Math.Min(lo, left);
                        hi = Math.Max(hi, left);
                        rightLo = Math.Min(rightLo, right);
                        rightHi = Math.Max(rightHi, right);
                    }
                }

                // Meter values belong to this callback only. The preview can span callbacks.
                leftPeak = Math.Max(leftPeak, Math.Max(Math.Abs(lo), Math.Abs(hi)));
                rightPeak = Math.Max(rightPeak, Math.Max(Math.Abs(rightLo), Math.Abs(rightHi)));
                leftMin = Math.Min(leftMin, lo);
                leftMax = Math.Max(leftMax, hi);
                rightMin = Math.Min(rightMin, rightLo);
                rightMax = Math.Max(rightMax, rightHi);

                long phase = accumulatedFrames + (long)frames * PeaksPerSecond;
                if (phase >= sampleRate)
                {
                    StorePeak();
                    phase -= sampleRate;
                }
                accumulatedFrames = (int)phase;
            }
            totalFrames += samples.Length / channels;
        }

        return (leftPeak, rightPeak);
    }

    // Store completed waveform peak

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

    // Copy visible peaks into the reusable rendering buffer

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
                Array.Copy(
                    peaks,
                    0,
                    destination,
                    firstLength,
                    count - firstLength);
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