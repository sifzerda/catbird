using System.IO;
using System.Text;
using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class WaveformPyramidService
{
    private const string Signature = "CATPEAKS";
    private const int CacheVersion = 2;

    private const int BaseFramesPerPeak = 256;
    private const int LevelCount = 6;
    private const int ReductionFactor = 4;

    private const int ChunkFrames = 16384;

    private const int HeaderSize = 44;

    // Generate persistent waveform cache

    public void Generate(
        string audioPath,
        string cachePath,
        AudioFormat format,
        CancellationToken cancellationToken = default)
    {
        var audioInfo = new FileInfo(audioPath);

        long originalSize = audioInfo.Length;
        long originalModified = audioInfo.LastWriteTimeUtc.Ticks;

        long totalFrames = format.GetFramesFromBytes(originalSize);

        if (totalFrames <= 0)
            return;

        var levels = CreateLevels(totalFrames);

        string temporaryPath =
            cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                65536))
            {
                using var writer = new BinaryWriter(
                    stream, Encoding.UTF8, leaveOpen: true);

                WriteHeader(
                    writer,
                    originalSize,
                    originalModified,
                    format,
                    totalFrames);

                BuildBaseLevel(
                    audioPath,
                    format,
                    writer,
                    totalFrames,
                    cancellationToken);

                writer.Flush();

                for (int i = 1; i < levels.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    BuildReducedLevel(
                        stream,
                        levels[i - 1],
                        levels[i],
                        cancellationToken);
                }

                stream.Flush();
            }

            cancellationToken.ThrowIfCancellationRequested();

            audioInfo.Refresh();

            if (audioInfo.Length != originalSize ||
                audioInfo.LastWriteTimeUtc.Ticks != originalModified)
            {
                throw new IOException(
                    "Audio changed during waveform generation.");
            }

            File.Move(temporaryPath, cachePath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    // Calculate level positions

    private static List<WaveformLevel> CreateLevels(long totalFrames)
    {
        var levels = new List<WaveformLevel>();

        int framesPerPeak = BaseFramesPerPeak;

        long offset = HeaderSize;

        for (int i = 0; i < LevelCount; i++)
        {
            long peakCount = (totalFrames - 1) / framesPerPeak + 1;

            var level = new WaveformLevel(
                framesPerPeak,
                peakCount,
                offset);

            levels.Add(level);

            offset = checked(offset + level.ByteSize);

            framesPerPeak *= ReductionFactor;
        }

        return levels;
    }

    // Write cache metadata

    private static void WriteHeader(
        BinaryWriter writer,
        long originalSize,
        long originalModified,
        AudioFormat format,
        long totalFrames)
    {
        writer.Write(Encoding.ASCII.GetBytes(Signature));

        writer.Write(CacheVersion);

        writer.Write(originalSize);
        writer.Write(originalModified);

        writer.Write(format.SampleRate);
        writer.Write(format.Channels);

        writer.Write(totalFrames);
    }

    // Generate highest-resolution peaks

    private static void BuildBaseLevel(
        string audioPath,
        AudioFormat format,
        BinaryWriter writer,
        long totalFrames,
        CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(audioPath, format);

        var buffer = System.Buffers.ArrayPool<float>.Shared.Rent(ChunkFrames * format.Channels);
        try
        {
            long position = 0;

            while (position < totalFrames)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int requested = (int)Math.Min(
                    ChunkFrames, totalFrames - position);

                int framesRead = reader.ReadFrames(
                    position,
                    buffer.AsSpan(0, requested * format.Channels));

                if (framesRead != requested)
                    throw new EndOfStreamException(
                        "Unexpected end of audio file.");

                for (int start = 0; start < framesRead; start += BaseFramesPerPeak)
                {
                    int end = Math.Min(
                        start + BaseFramesPerPeak, framesRead);

                    float leftMin = float.MaxValue;
                    float leftMax = float.MinValue;

                    float rightMin = float.MaxValue;
                    float rightMax = float.MinValue;

                    for (int i = start; i < end; i++)
                    {
                        int index = i * format.Channels;

                        float left = buffer[index];

                        float right = format.Channels == 2
                            ? buffer[index + 1]
                            : left;

                        if (left < leftMin)
                            leftMin = left;

                        if (left > leftMax)
                            leftMax = left;

                        if (right < rightMin)
                            rightMin = right;

                        if (right > rightMax)
                            rightMax = right;
                    }

                    writer.Write(leftMin);
                    writer.Write(leftMax);

                    writer.Write(rightMin);
                    writer.Write(rightMax);
                }

                position += framesRead;
            }
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(buffer, clearArray: true);
        }
    }

    // Generate lower-resolution peaks

    private static void BuildReducedLevel(
        FileStream stream,
        WaveformLevel source,
        WaveformLevel destination,
        CancellationToken cancellationToken)
    {
        using var reader = new BinaryReader(
            stream, Encoding.UTF8, leaveOpen: true);

        using var writer = new BinaryWriter(
            stream, Encoding.UTF8, leaveOpen: true);

        const int batchSize = 4096;

        WaveformPeak[] reduced = new WaveformPeak[batchSize];

        long sourceIndex = 0;
        long destinationIndex = 0;

        while (sourceIndex < source.PeakCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            stream.Position = source.FileOffset +
                sourceIndex * WaveformPeak.ByteSize;

            int count = 0;

            while (count < batchSize && sourceIndex < source.PeakCount)
            {
                WaveformPeak peak = ReadPeak(reader);

                sourceIndex++;

                for (int i = 1; i < ReductionFactor; i++)
                {
                    if (sourceIndex >= source.PeakCount)
                        break;

                    peak = WaveformPeak.Combine(peak, ReadPeak(reader));

                    sourceIndex++;
                }

                reduced[count++] = peak;
            }

            stream.Position = destination.FileOffset +
                destinationIndex * WaveformPeak.ByteSize;

            for (int i = 0; i < count; i++)
            {
                writer.Write(reduced[i].LeftMin);
                writer.Write(reduced[i].LeftMax);

                writer.Write(reduced[i].RightMin);
                writer.Write(reduced[i].RightMax);
            }

            writer.Flush();

            destinationIndex += count;
        }

        if (destinationIndex != destination.PeakCount)
            throw new InvalidDataException("Incorrect waveform level size.");
    }

    // Read individual peak

    private static WaveformPeak ReadPeak(BinaryReader reader)
    {
        return new WaveformPeak(
            reader.ReadSingle(),
            reader.ReadSingle(),
            reader.ReadSingle(),
            reader.ReadSingle());
    }

    // Read the most appropriate waveform resolution

    public WaveformData? TryLoad(
        string audioPath,
        string cachePath,
        AudioFormat format,
        long startFrame = 0,
        long? endFrame = null,
        int targetPeaks = 16384,
        CancellationToken cancellationToken = default,
        int? exactStride = null)
    {
        if (!File.Exists(cachePath) || !File.Exists(audioPath))
            return null;

        try
        {
            var audioInfo = new FileInfo(audioPath);

            using var stream = new FileStream(
                cachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                65536);

            using var reader = new BinaryReader(stream);

            string signature = Encoding.ASCII.GetString(
                reader.ReadBytes(Signature.Length));

            if (signature != Signature)
                return null;

            int version = reader.ReadInt32();

            if (version != CacheVersion)
                return null;

            long originalSize = reader.ReadInt64();
            long originalModified = reader.ReadInt64();

            int sampleRate = reader.ReadInt32();
            int channels = reader.ReadInt32();

            long totalFrames = reader.ReadInt64();

            if (originalSize != audioInfo.Length ||
                originalModified != audioInfo.LastWriteTimeUtc.Ticks ||
                sampleRate != format.SampleRate ||
                channels != format.Channels ||
                totalFrames != format.GetFramesFromBytes(originalSize) ||
                totalFrames <= 0)
            {
                return null;
            }

            var levels = CreateLevels(totalFrames);

            var finalLevel = levels[^1];

            if (stream.Length != finalLevel.FileOffset + finalLevel.ByteSize)
                return null;

            startFrame = Math.Clamp(startFrame, 0L, totalFrames - 1);

            long end = Math.Clamp(
                endFrame ?? totalFrames, startFrame + 1, totalFrames);

            long visibleFrames = end - startFrame;

            targetPeaks = Math.Clamp(targetPeaks, 256, 65536);

            WaveformLevel selectedLevel = levels[0];

            // Choose a resolution with sufficient visible detail

            foreach (var level in levels)
            {
                if (visibleFrames / level.FramesPerPeak >= targetPeaks)
                    selectedLevel = level;
                else
                    break;
            }

            if (exactStride is int stride)
            {
                int index = levels.FindIndex(level => level.FramesPerPeak == stride);
                if (index < 0) return null;
                selectedLevel = levels[index];
            }

            long firstPeak = startFrame / selectedLevel.FramesPerPeak;

            long lastPeak = (end - 1) / selectedLevel.FramesPerPeak;

            long count = lastPeak - firstPeak + 1;

            if (count > 1000000)
                return null;

            int peakCount = checked((int)count);

            float[] left = new float[peakCount * 2];
            float[] right = new float[peakCount * 2];

            stream.Position = selectedLevel.FileOffset +
                firstPeak * WaveformPeak.ByteSize;

            for (int i = 0; i < peakCount; i++)
            {
                if (i % 4096 == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                var peak = ReadPeak(reader);

                if (!float.IsFinite(peak.LeftMin) ||
                    !float.IsFinite(peak.LeftMax) ||
                    !float.IsFinite(peak.RightMin) ||
                    !float.IsFinite(peak.RightMax) ||
                    peak.LeftMin > peak.LeftMax ||
                    peak.RightMin > peak.RightMax)
                {
                    return null;
                }

                int index = i * 2;

                left[index] = peak.LeftMin;
                left[index + 1] = peak.LeftMax;

                right[index] = peak.RightMin;
                right[index + 1] = peak.RightMax;
            }

            return new WaveformData(
                left,
                right,
                sampleRate,
                totalFrames,
                firstPeak * selectedLevel.FramesPerPeak,
                selectedLevel.FramesPerPeak);
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException ||
            ex is InvalidDataException)
        {
            return null;
        }
    }
}
