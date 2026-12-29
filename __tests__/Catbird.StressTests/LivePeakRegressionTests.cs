using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunLivePeakRegressionTests()
    {
        foreach (int rate in new[] { 44100, 48000, 96000, 192000 })
        foreach (int channels in new[] { 1, 2 })
            Run($"Live waveform reference comparison {rate} Hz, {channels} ch",
                () => CompareLivePeaks(rate, channels));

        Run("Live meter isolation, partial peak reset and bounded allocation", () =>
        {
            var live = new LiveWaveformBuffer();
            live.Reset(48000);
            live.Process(new float[] { -1.5f, .5f }, 2);
            var quiet = live.Process(new float[] { .125f, -.25f }, 2);
            Check(quiet == (.125f, .25f), "Previous callback leaked into meter");
            live.Reset(48000);
            var silence = new float[480];
            live.Process(silence, 2);
            var peaks = new LivePeak[LiveWaveformBuffer.Capacity];
            Check(live.CopyTo(peaks, out _) == 1 && peaks[0] == default(LivePeak), "Reset retained partial peak");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4096; i++) live.Process(silence, 2);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(allocated == 0, $"Live processing allocated {allocated} bytes after warmup");
        });
    }

    private static void CompareLivePeaks(int rate, int channels)
    {
        var live = new LiveWaveformBuffer();
        live.Reset(rate);
        var expected = new List<LivePeak>();
        var random = new Random(rate + channels);
        int phase = 0, total = 0, iteration = 0;
        int limit = rate * (rate == 44100 ? 11 : 1) + 37;
        float lmin = float.PositiveInfinity, lmax = float.NegativeInfinity;
        float rmin = lmin, rmax = lmax;
        int[] sizes = [1, 219, 2, 221, 17, 997, 4096, 3];
        float[] samples = new float[4096 * channels];
        while (total < limit)
        {
            int n = Math.Min(limit - total, sizes[iteration++ % sizes.Length]);
            var block = samples.AsSpan(0, n * channels);
            for (int i = 0; i < block.Length; i++)
                block[i] = random.Next(-8192, 8193) / 4096f;
            if (iteration % 5 == 0) block[0] = float.NaN;
            if (iteration % 7 == 0) block[^1] = float.PositiveInfinity;
            float left = 0, right = 0;
            for (int i = 0; i < block.Length; i += channels)
            {
                float l = block[i], r = block[i + channels - 1];
                if (!float.IsFinite(l)) l = 0;
                if (!float.IsFinite(r)) r = 0;
                left = Math.Max(left, Math.Abs(l));
                right = Math.Max(right, Math.Abs(r));
                lmin = Math.Min(lmin, l);
                lmax = Math.Max(lmax, l);
                rmin = Math.Min(rmin, r);
                rmax = Math.Max(rmax, r);
                phase += LiveWaveformBuffer.PeaksPerSecond;
                if (phase < rate) continue;
                phase -= rate;
                expected.Add(new LivePeak(lmin, lmax, rmin, rmax));
                lmin = rmin = float.PositiveInfinity;
                lmax = rmax = float.NegativeInfinity;
            }
            Check(live.Process(block, channels) == (left, right), "Meter discrepancy");
            total += n;
        }
        var actual = new LivePeak[LiveWaveformBuffer.Capacity];
        int count = live.CopyTo(actual, out double duration);
        Check(duration == (double)total / rate, "Duration drift");
        Check(actual.Take(count).SequenceEqual(expected.TakeLast(actual.Length)), "Peak timing or order changed");
    }
}
