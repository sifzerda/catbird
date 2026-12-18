using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class WaveformDataService
{
    private const int MaxBuckets = 32768;
    private const int ChunkFrames = 16384;

    public Task<WaveformData> LoadAsync(string audioPath, AudioFormat format, CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Load(audioPath, format, cancellationToken), cancellationToken);
    }

    private static WaveformData Load(string audioPath, AudioFormat format, CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(audioPath, format);

        long totalFrames = reader.FrameCount;

        if (totalFrames == 0)
        {
            return new WaveformData(
                Array.Empty<float>(),
                Array.Empty<float>(),
                format.SampleRate,
                0);
        }

        int bucketCount = (int)Math.Min(totalFrames, MaxBuckets);

        float[] left = new float[bucketCount * 2];
        float[] right = new float[bucketCount * 2];
        float[] buffer = new float[ChunkFrames * format.Channels];

        for (int i = 0; i < bucketCount; i++)
        {
            int index = i * 2;

            left[index] = float.MaxValue;
            left[index + 1] = float.MinValue;

            right[index] = float.MaxValue;
            right[index + 1] = float.MinValue;
        }

        long position = 0;

        while (position < totalFrames)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int requestedFrames = (int)Math.Min(ChunkFrames, totalFrames - position);
            int framesRead = reader.ReadFrames(position, buffer.AsSpan(0, requestedFrames * format.Channels));

            if (framesRead == 0)
                throw new System.IO.EndOfStreamException("Audio file ended unexpectedly.");

            for (int i = 0; i < framesRead; i++)
            {
                long frame = position + i;

                int bucket = (int)(frame * bucketCount / totalFrames);

                int peakIndex = bucket * 2;
                int sampleIndex = i * format.Channels;

                float leftSample = buffer[sampleIndex];
                float rightSample = format.Channels == 2 ? buffer[sampleIndex + 1] : leftSample;

                if (leftSample < left[peakIndex])
                    left[peakIndex] = leftSample;

                if (leftSample > left[peakIndex + 1])
                    left[peakIndex + 1] = leftSample;

                if (rightSample < right[peakIndex])
                    right[peakIndex] = rightSample;

                if (rightSample > right[peakIndex + 1])
                    right[peakIndex + 1] = rightSample;
            }

            position += framesRead;
        }

        return new WaveformData(left, right, format.SampleRate, totalFrames);
    }
}