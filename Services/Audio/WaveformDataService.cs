using System.Diagnostics;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

public sealed class WaveformDataService
{
    private const int MaxBuckets = 32768;
    private const int ChunkFrames = 16384;
    private readonly WaveformPyramidService pyramidService = new();

    public Task<WaveformData> LoadAsync(
        string audioPath,
        AudioFormat format,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            string directory = Path.GetDirectoryName(audioPath)
                ?? throw new IOException("Invalid audio directory.");

            string cachePath = Path.Combine(directory, "waveform.peaks");

            var cached = pyramidService.TryLoad(
                audioPath,
                cachePath,
                format,
                cancellationToken: cancellationToken);

            if (cached != null)
            {
                Debug.WriteLine($"Waveform pyramid loaded: {cachePath}");

                return cached;
            }

            Debug.WriteLine($"Generating waveform pyramid: {audioPath}");

            try
            {
                pyramidService.Generate(
                    audioPath,
                    cachePath,
                    format,
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var generated = pyramidService.TryLoad(
                    audioPath,
                    cachePath,
                    format,
                    cancellationToken: cancellationToken);

                if (generated != null)
                    return generated;
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.WriteLine($"Waveform cache unavailable: {ex.Message}");
            }

            return Load(audioPath, format, cancellationToken);

        }, cancellationToken);
    }

    // Generate a waveform from a non-destructive editing timeline

    public Task<WaveformData> LoadTimelineAsync(
        RecordingSession session,
        AudioTimeline timeline,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(timeline);

        Guid sourceId = session.Id;
        string audioPath = session.AudioPath;

        int sampleRate = session.SampleRate;
        int channels = session.Channels;
        int bitsPerSample = session.BitsPerSample;

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (timeline.SampleRate != sampleRate ||
                timeline.Channels != channels)
            {
                throw new InvalidDataException(
                    "Timeline format does not match the recording.");
            }

            if (channels is not (1 or 2))
                throw new InvalidDataException(
                    "Unsupported channel count.");

            if (bitsPerSample != 32)
                throw new InvalidDataException(
                    "Expected 32-bit floating-point audio.");

            if (timeline.IsEmpty)
            {
                return new WaveformData(
                    Array.Empty<float>(),
                    Array.Empty<float>(),
                    sampleRate,
                    0);
            }

            if (!File.Exists(audioPath))
                throw new FileNotFoundException(
                    "Recording audio not found.", audioPath);

            using var reader = new AudioTimelineReader(
                timeline,
                id => id == sourceId
                    ? audioPath
                    : throw new InvalidDataException(
                        "Unknown audio source."));

            return GenerateTimelineWaveform(reader, cancellationToken);

        }, cancellationToken);
    }

    // Generate minimum and maximum waveform peaks

    private static WaveformData GenerateTimelineWaveform(
        AudioTimelineReader reader,
        CancellationToken cancellationToken)
    {
        long totalFrames = reader.TotalFrames;

        int channels = reader.Channels;
        int bucketCount = (int)Math.Min(totalFrames, MaxBuckets);

        float[] left = new float[bucketCount * 2];
        float[] right = new float[bucketCount * 2];

        float[] buffer = new float[ChunkFrames * channels];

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

            int samplesRead = reader.Read(buffer.AsSpan());

            if (samplesRead == 0)
                throw new EndOfStreamException(
                    "Audio timeline ended unexpectedly.");

            if (samplesRead % channels != 0)
                throw new InvalidDataException(
                    "Incomplete audio frame encountered.");

            int framesRead = samplesRead / channels;

            for (int i = 0; i < framesRead; i++)
            {
                long frame = position + i;

                int bucket = (int)(frame * bucketCount / totalFrames);

                int peakIndex = bucket * 2;
                int sampleIndex = i * channels;

                float leftSample = buffer[sampleIndex];

                float rightSample = channels == 2
                    ? buffer[sampleIndex + 1]
                    : leftSample;

                if (!float.IsFinite(leftSample) ||
                    !float.IsFinite(rightSample))
                {
                    throw new InvalidDataException("Invalid waveform sample detected.");
                }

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

        cancellationToken.ThrowIfCancellationRequested();

        return new WaveformData(
            left,
            right,
            reader.SampleRate,
            totalFrames);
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