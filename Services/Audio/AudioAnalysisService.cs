using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;

namespace Catbird.Services.Audio;

public sealed class AudioAnalysisService
{
    private const int BufferSize = 262144;

    // Analyse an existing recording

    public Task<AudioLevelAnalysis> AnalyseAsync(
        RecordingSession session,
        CancellationToken cancellationToken = default)
    {
        string path = session.AudioPath;
        int channels = session.Channels;
        int bitsPerSample = session.BitsPerSample;

        return Task.Run(
            () => Analyse(path, channels, bitsPerSample, cancellationToken),
            cancellationToken);
    }

    // Process audio in small blocks

    private static AudioLevelAnalysis Analyse(
        string path,
        int channels,
        int bitsPerSample,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Recording audio not found.", path);

        if (channels is not (1 or 2))
            throw new InvalidDataException("Unsupported channel count.");

        if (bitsPerSample != 32)
            throw new InvalidDataException("Expected 32-bit floating-point audio.");

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            65536,
            FileOptions.SequentialScan);

        int bytesPerFrame = channels * sizeof(float);

        if (stream.Length % bytesPerFrame != 0)
            throw new InvalidDataException("Recording contains incomplete frames.");

        byte[] buffer = new byte[BufferSize];

        float leftPeak = 0;
        float rightPeak = 0;

        double leftSum = 0;
        double rightSum = 0;

        long frames = 0;
        long clippedSamples = 0;

        while (stream.Position < stream.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int count = (int)Math.Min(
                buffer.Length, stream.Length - stream.Position);

            stream.ReadExactly(buffer.AsSpan(0, count));

            var samples = MemoryMarshal.Cast<byte, float>(
                buffer.AsSpan(0, count));

            for (int i = 0; i < samples.Length; i += channels)
            {
                float left = samples[i];

                float right = channels == 2
                    ? samples[i + 1]
                    : left;

                if (!float.IsFinite(left) || !float.IsFinite(right))
                    throw new InvalidDataException("Invalid audio sample detected.");

                float absoluteLeft = Math.Abs(left);
                float absoluteRight = Math.Abs(right);

                leftPeak = Math.Max(leftPeak, absoluteLeft);
                rightPeak = Math.Max(rightPeak, absoluteRight);

                leftSum += (double)left * left;
                rightSum += (double)right * right;

                if (absoluteLeft >= 1.0f)
                    clippedSamples++;

                if (channels == 2 && absoluteRight >= 1.0f)
                    clippedSamples++;

                frames++;
            }
        }

        return new AudioLevelAnalysis
        {
            LeftPeak = leftPeak,
            RightPeak = rightPeak,

            LeftRms = frames > 0
                ? Math.Sqrt(leftSum / frames)
                : 0,

            RightRms = frames > 0
                ? Math.Sqrt(rightSum / frames)
                : 0,

            FrameCount = frames,

            ClippedSamples = clippedSamples
        };
    }
}