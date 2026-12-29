using System.IO;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

public sealed class AudioAnalysisService
{
    private const int BufferSize = 65536;

    // Analyse an original recording

    public Task<AudioLevelAnalysis> AnalyseAsync(
        RecordingSession session,
        CancellationToken cancellationToken = default)
    {
        var timeline = AudioTimeline.FromRecording(
            session.Id,
            session.FrameCount,
            session.SampleRate,
            session.Channels);

        return AnalyseTimelineAsync(session, timeline, cancellationToken);
    }

    // Analyse an edited recording

    public Task<AudioLevelAnalysis> AnalyseTimelineAsync(
        RecordingSession session,
        AudioTimeline timeline,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(timeline);

        string path = session.AudioPath;
        Guid sourceId = session.Id;
        int channels = session.Channels;
        int sampleRate = session.SampleRate;
        int bitsPerSample = session.BitsPerSample;

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(path))
                throw new FileNotFoundException(
                    "Recording audio not found.", path);

            if (channels is not (1 or 2))
                throw new InvalidDataException(
                    "Unsupported channel count.");

            if (bitsPerSample != 32)
                throw new InvalidDataException(
                    "Expected 32-bit floating-point audio.");

            if (timeline.Channels != channels ||
                timeline.SampleRate != sampleRate)
            {
                throw new InvalidDataException(
                    "Timeline audio format does not match the recording.");
            }

            int bytesPerFrame = channels * sizeof(float);

            if (new FileInfo(path).Length % bytesPerFrame != 0)
                throw new InvalidDataException(
                    "Recording contains incomplete frames.");

            using var reader = new AudioTimelineReader(
                timeline,
                id => ClipFiles.Resolve(path, sourceId, id));

            return Analyse(reader, cancellationToken);

        }, cancellationToken);
    }

    // Analyse audio in bounded blocks

    private static AudioLevelAnalysis Analyse(
        AudioTimelineReader reader,
        CancellationToken cancellationToken)
    {
        var buffer = System.Buffers.ArrayPool<float>.Shared.Rent(BufferSize);
        try
        {
            int channels = reader.Channels;

            float leftPeak = 0;
            float rightPeak = 0;

            double leftSum = 0;
            double rightSum = 0;

            long frames = 0;
            long clippedSamples = 0;

            while (!reader.EndOfStream)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int count = reader.Read(buffer.AsSpan(0, BufferSize));

                if (count == 0)
                    throw new EndOfStreamException(
                        "Unexpected end of audio timeline.");

                for (int i = 0; i < count; i += channels)
                {
                    float left = buffer[i];

                    float right = channels == 2
                        ? buffer[i + 1]
                        : left;

                    if (!float.IsFinite(left) || !float.IsFinite(right))
                        throw new InvalidDataException(
                            "Invalid audio sample detected.");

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
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(buffer, clearArray: true);
        }
    }
}
