using System.IO;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class WaveformViewportService
{
    private readonly WaveformPyramidService pyramidService = new();

    private const int RawFrameThreshold = 256;

    private const int MaximumRawFrames = 2000000;

    public Task<WaveformViewport?> LoadAsync(
        string audioPath,
        AudioFormat format,
        long totalFrames,
        long startFrame,
        long endFrame,
        int width,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (totalFrames <= 0 || width <= 0)
                return null;

            startFrame = Math.Clamp(startFrame, 0L, totalFrames - 1);

            endFrame = Math.Clamp(endFrame, startFrame + 1, totalFrames);

            long visibleFrames = endFrame - startFrame;

            double framesPerPixel = (double)visibleFrames / width;

            // Read original audio for detailed views

            if (framesPerPixel < RawFrameThreshold &&
                visibleFrames <= MaximumRawFrames)
            {
                return LoadRawAudio(
                    audioPath,
                    format,
                    totalFrames,
                    startFrame,
                    endFrame,
                    cancellationToken);
            }

            // Otherwise read the appropriate cached resolution

            string directory = Path.GetDirectoryName(audioPath)
                ?? throw new IOException("Invalid audio directory.");

            string cachePath = Path.Combine(directory, "waveform.peaks");

            var data = pyramidService.TryLoad(
                audioPath,
                cachePath,
                format,
                startFrame,
                endFrame,
                Math.Max(256, width * 2),
                cancellationToken);

            if (data == null)
                return null;

            return new WaveformViewport(
                data.LeftChannel,
                data.RightChannel,
                data.FirstFrame,
                data.TotalFrames,
                data.SampleRate,
                data.FramesPerPeak);

        }, cancellationToken);
    }

    public Task<WaveformViewport?> LoadTimelineAsync(RecordingSession session,
        Catbird.Models.Editing.AudioTimeline timeline, long startFrame, long endFrame,
        int width, CancellationToken cancellationToken = default)
    {
        var id = session.Id;
        var path = session.AudioPath;
        return Task.Run<WaveformViewport?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            long total = timeline.TotalFrames;
            if (width <= 0 || total == 0) return null;
            long start = Math.Clamp(startFrame, 0L, total - 1);
            long end = Math.Clamp(endFrame, start + 1, total);
            if (end - start > MaximumRawFrames || (double)(end - start) / width >= RawFrameThreshold)
                return null; // Use the edited overview instead of the original peak cache.

            using var reader = new Editing.AudioTimelineReader(timeline, source =>
                Editing.ClipFiles.Resolve(path, id, source));
            long first = Math.Max(0, start - 1);
            int count = checked((int)((end < total ? end + 1 : total) - first));
            reader.Seek(first);
            var left = new float[count];
            var right = new float[count];
            int channels = reader.Channels;
            var data = System.Buffers.ArrayPool<float>.Shared.Rent(Math.Min(count, 16384) * channels);
            try
            {
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(count - offset, 16384);
                    if (reader.Read(data.AsSpan(0, n * channels)) != n * channels)
                        throw new EndOfStreamException();
                    for (int i = 0; i < n; i++)
                    {
                        left[offset + i] = data[i * channels];
                        right[offset + i] = data[i * channels + channels - 1];
                    }
                    offset += n;
                }
                return new WaveformViewport(left, right, first, total, reader.SampleRate, 1);
            }
            finally
            {
                System.Buffers.ArrayPool<float>.Shared.Return(data, clearArray: true);
            }
        }, cancellationToken);
    }

    // Read individual PCM samples

    private static WaveformViewport LoadRawAudio(
        string audioPath,
        AudioFormat format,
        long totalFrames,
        long startFrame,
        long endFrame,
        CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(audioPath, format);

        // Include neighbouring samples for continuous line rendering.

        long firstFrame = Math.Max(0, startFrame - 1);

        long lastFrame = Math.Min(totalFrames, endFrame + 1);

        int frameCount = checked((int)(lastFrame - firstFrame));

        float[] left = new float[frameCount];
        float[] right = new float[frameCount];

        const int chunkFrames = 16384;

        var buffer = System.Buffers.ArrayPool<float>.Shared.Rent(Math.Min(frameCount, chunkFrames) * format.Channels);
        try
        {
            int position = 0;

            while (position < frameCount)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int requested = Math.Min(chunkFrames, frameCount - position);

                int framesRead = reader.ReadFrames(
                    firstFrame + position,
                    buffer.AsSpan(0, requested * format.Channels));

                if (framesRead != requested)
                    throw new EndOfStreamException(
                        "Unable to read the selected audio region.");

                for (int i = 0; i < framesRead; i++)
                {
                    int index = i * format.Channels;

                    left[position + i] = buffer[index];

                    right[position + i] = format.Channels == 2
                        ? buffer[index + 1]
                        : buffer[index];
                }

                position += framesRead;
            }

            return new WaveformViewport(
                left,
                right,
                firstFrame,
                totalFrames,
                format.SampleRate,
                1);
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(buffer, clearArray: true);
        }
    }
}
