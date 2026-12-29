using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

internal static class ExportSampleWriter
{
    private const int BlockSamples = 32768;

    internal static long Write(AudioTimelineReader reader, Stream output, WavEncoding encoding,
        IProgress<int>? progress, CancellationToken token, bool clampFloat = false)
    {
        int bytes = (int)encoding / 8;
        int scale = bytes == 2 ? 32768 : 8388608;
        long over = 0;
        long started = Stopwatch.GetTimestamp();
        float[] buffer = ArrayPool<float>.Shared.Rent(BlockSamples);
        try
        {
            while (!reader.EndOfStream)
            {
                token.ThrowIfCancellationRequested();
                int count = reader.Read(buffer.AsSpan(0, BlockSamples));
                if (count == 0) throw new EndOfStreamException("Audio ended before the last frame.");
                var samples = buffer.AsSpan(0, count);
                var data = MemoryMarshal.AsBytes(samples);
                for (int i = 0, j = 0; i < count; i++, j += bytes)
                {
                    float sample = samples[i];
                    if (!float.IsFinite(sample)) throw new InvalidDataException("Invalid audio sample.");
                    if (Math.Abs(sample) > 1)
                    {
                        over++;
                        if (clampFloat) samples[i] = Math.Clamp(sample, -1f, 1f);
                    }
                    // Windows float PCM is already little-endian. Pack narrower PCM forward
                    // in the same buffer, overwriting only samples already consumed.
                    if (bytes == 4) continue;
                    int value = Math.Clamp((int)Math.Round(Math.Clamp(sample, -1f, 1f) * scale), -scale, scale - 1);
                    data[j] = unchecked((byte)value);
                    data[j + 1] = unchecked((byte)(value >> 8));
                    if (bytes == 3) data[j + 2] = unchecked((byte)(value >> 16));
                }
                output.Write(data[..(count * bytes)]);
                if (progress != null && Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 100)
                {
                    progress.Report(Math.Min(99, (int)(100.0 * reader.PositionFrames / reader.TotalFrames)));
                    started = Stopwatch.GetTimestamp();
                }
            }
            return over;
        }
        finally { ArrayPool<float>.Shared.Return(buffer, clearArray: true); }
    }
}
