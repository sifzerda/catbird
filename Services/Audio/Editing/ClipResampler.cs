using System.IO;
using System.Runtime.InteropServices;

namespace Catbird.Services.Audio.Editing;

// Rational frame positions avoid accumulated timing error over long clips.
internal static class ClipResampler
{
    internal static long Length(long frames, int inputRate, int outputRate)
    {
        if (inputRate is < 8000 or > 384000 || outputRate is < 8000 or > 384000)
            throw new InvalidDataException("Unsupported sample rate.");
        return Math.Max(1L, checked((frames * outputRate + inputRate / 2) / inputRate));
    }

    internal static void Write(AudioTimelineReader reader, Stream output, int channels,
        int rate, CancellationToken token)
    {
        int sourceRate = reader.SampleRate;
        int sourceChannels = reader.Channels;
        long count = Length(reader.TotalFrames, sourceRate, rate);
        double ratio = Math.Max(1.0, (double)sourceRate / rate);
        int radius = (int)Math.Ceiling(32 * ratio);
        int taps = radius * 2;
        int block = (int)(16384 / ratio);
        var samples = new float[(16386 + taps) * sourceChannels];
        var converted = new float[block * channels];
        // A low-pass windowed sinc suppresses aliasing when downsampling.
        int phases = Math.Min(1024, rate);
        var table = new double[phases + 1][];
        double cutoff = 0.94 / ratio;
        for (long start = 0; start < count; start += block)
        {
            token.ThrowIfCancellationRequested();
            int n = (int)Math.Min(block, count - start);
            long first = Math.Max(0, start * sourceRate / rate - radius);
            long last = Math.Min(reader.TotalFrames, (start + n - 1) * sourceRate / rate + radius + 1);
            int size = checked((int)(last - first) * sourceChannels);
            reader.Seek(first);
            if (reader.Read(samples.AsSpan(0, size)) != size)
                throw new EndOfStreamException("Incomplete source clip.");

            for (int i = 0; i < n; i++)
            {
                long position = (start + i) * sourceRate;
                int centre = checked((int)(position / rate - first));
                int phase = (int)(((position % rate) * phases + rate / 2) / rate);
                var kernel = table[phase] ??= Kernel(radius, (double)phase / phases, cutoff);
                int origin = centre - radius + 1;
                double left = 0, right = 0;
                for (int j = 0; j < taps; j++)
                {
                    int offset = Math.Clamp(origin + j, 0, size / sourceChannels - 1) * sourceChannels;
                    left += samples[offset] * kernel[j];
                    if (sourceChannels == 2) right += samples[offset + 1] * kernel[j];
                }
                if (sourceChannels == 1) right = left;
                if (!float.IsFinite((float)left) || !float.IsFinite((float)right))
                    throw new InvalidDataException("Invalid converted sample.");
                if (channels == 1) converted[i] = (float)((left + right) * 0.5);
                else { converted[2*i] = (float)left; converted[2*i+1] = (float)right; }
            }
            output.Write(MemoryMarshal.AsBytes(converted.AsSpan(0, n * channels)));
        }
    }

    private static double[] Kernel(int radius, double fraction, double cutoff)
    {
        var coefficients = new double[2 * radius];
        double sum = 0;
        for (int i = 0; i < coefficients.Length; i++)
        {
            double x = i - radius + 1 - fraction;
            double angle = Math.PI * x / radius;
            double window = 0.42 + 0.5 * Math.Cos(angle) + 0.08 * Math.Cos(2 * angle);
            double sinc = x == 0 ? cutoff : Math.Sin(Math.PI * x * cutoff) / (Math.PI * x);
            coefficients[i] = window * sinc;
            sum += coefficients[i];
        }
        for (int i = 0; i < coefficients.Length; i++) coefficients[i] /= sum;
        return coefficients;
    }
}
