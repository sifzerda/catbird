using System.Buffers;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

// Per-workspace cache. History owns timelines. Cached overviews do not keep them alive.
internal sealed class EditedWaveformCache
{
    private const int MaxPairs = 32768;
    private const int Chunk = 16384;
    private readonly List<Entry> entries = new();
    private readonly object gate = new();
    private sealed record Entry(WeakReference<AudioTimeline> Timeline, Guid Owner, string Path,
        Stamp[] Files, WaveformData Data);
    private readonly record struct Stamp(Guid Id, long Bytes, long Modified);
    private long hits, reused, scanned;
    internal long Hits => Interlocked.Read(ref hits);
    internal long Reused => Interlocked.Read(ref reused);
    internal long Scanned => Interlocked.Read(ref scanned);

    private static Stamp[] Inspect(AudioTimeline timeline, Guid owner, string path, CancellationToken token)
    {
        var seen = new HashSet<Guid>();
        var files = new List<Stamp>();
        foreach (var part in timeline.Segments)
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(part.SourceId)) continue;
            var info = new FileInfo(ClipFiles.Resolve(path, owner, part.SourceId));
            files.Add(new(part.SourceId, info.Length, info.LastWriteTimeUtc.Ticks));
        }
        return files.ToArray();
    }

    // WaveformData exposes mutable arrays, so keep private copies.
    private static WaveformData Copy(WaveformData data) => new(
        (float[])data.LeftChannel.Clone(), (float[])data.RightChannel.Clone(),
        data.SampleRate, data.TotalFrames, 0, data.FramesPerPeak);

    internal WaveformData Load(AudioTimeline timeline, Guid owner, string path,
        WaveformPyramidService pyramid, CancellationToken token)
    {
        var files = Inspect(timeline, owner, path, token);
        lock (gate)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (!entry.Timeline.TryGetTarget(out var key)) { entries.RemoveAt(i); continue; }
                if (!ReferenceEquals(key, timeline) || entry.Owner != owner || entry.Path != path) continue;
                entries.RemoveAt(i);
                if (!entry.Files.SequenceEqual(files)) break;
                token.ThrowIfCancellationRequested();
                entries.Add(entry);
                Interlocked.Increment(ref hits);
                return Copy(entry.Data);
            }
        }

        using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(path, owner, id));
        var result = Generate(timeline, reader, owner, path, pyramid, token);
        token.ThrowIfCancellationRequested();
        if (files.Length <= 128 && files.SequenceEqual(Inspect(timeline, owner, path, token)))
        {
            var snapshot = Copy(result);
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (entries.Count >= 4) entries.RemoveAt(0);
                entries.Add(new(new WeakReference<AudioTimeline>(timeline), owner, path, files, snapshot));
            }
        }
        return result;
    }

    private WaveformData Generate(AudioTimeline timeline, AudioTimelineReader reader, Guid owner,
        string path, WaveformPyramidService pyramid, CancellationToken token)
    {
        long total = timeline.TotalFrames;
        int stride = checked((int)(1 + (total - 1) / MaxPairs));
        // Choose an existing pyramid resolution for longer timelines.
        if (total >= 256L * 2048 && stride <= 262144)
        {
            int step = 256;
            while (step < stride) step *= 4;
            stride = step;
        }
        int pairs = checked((int)(1 + (total - 1) / stride));
        float[] left = new float[pairs * 2], right = new float[pairs * 2];
        for (int i = 0; i < left.Length; i += 2)
        {
            left[i] = right[i] = float.PositiveInfinity;
            left[i + 1] = right[i + 1] = float.NegativeInfinity;
        }

        int channels = timeline.Channels;
        var format = new AudioFormat(timeline.SampleRate, channels);
        string cache = Path.Combine(Path.GetDirectoryName(path)!, "waveform.peaks");
        var buffer = ArrayPool<float>.Shared.Rent(Chunk * channels);
        long position = 0;

        void Raw(long end)
        {
            if (position >= end) return;
            if (reader.PositionFrames != position) reader.Seek(position);
            while (position < end)
            {
                token.ThrowIfCancellationRequested();
                int n = (int)Math.Min(Chunk, end - position);
                if (reader.Read(buffer.AsSpan(0, n * channels)) != n * channels)
                    throw new EndOfStreamException("Incomplete timeline.");
                int j = 0;
                while (j < n)
                {
                    int index = (int)(position / stride) * 2;
                    int take = (int)Math.Min(n - j, stride - position % stride);
                    int stop = j + take;
                    while (j < stop)
                    {
                        float l = buffer[j * channels], r = buffer[j * channels + channels - 1];
                        if (!float.IsFinite(l) || !float.IsFinite(r))
                            throw new InvalidDataException("Invalid audio sample.");
                        left[index] = Math.Min(left[index], l);
                        left[index + 1] = Math.Max(left[index + 1], l);
                        right[index] = Math.Min(right[index], r);
                        right[index + 1] = Math.Max(right[index + 1], r);
                        j++;
                    }
                    position += take;
                }
                Interlocked.Add(ref scanned, n);
            }
        }

        try
        {
            foreach (var segment in timeline.Segments)
            {
                token.ThrowIfCancellationRequested();
                long end = position + segment.FrameCount;
                // Reuse only complete, exactly aligned buckets. A cut or gain boundary
                // inside a bucket must never include an out-of-selection transient.
                if (stride >= 256 && stride <= 262144 && segment.SourceId == owner &&
                    position % stride == segment.StartFrame % stride && segment.FrameCount >= 2L * stride)
                {
                    long offset = (stride - position % stride) % stride;
                    long start = segment.StartFrame + offset;
                    int count = (int)((segment.FrameCount - offset) / stride);
                    var peaks = pyramid.TryLoad(path, cache, format, start, start + (long)count * stride,
                        cancellationToken: token, exactStride: stride);
                    if (peaks != null && peaks.FirstFrame == start && peaks.PeakCount == 2 * count)
                    {
                        Raw(position + offset);
                        int target = (int)(position / stride) * 2;
                        for (int i = 0; i < count * 2; i++)
                        {
                            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                            float l = (float)(peaks.LeftChannel[i] * segment.Gain);
                            float r = (float)(peaks.RightChannel[i] * segment.Gain);
                            if (!float.IsFinite(l) || !float.IsFinite(r))
                                throw new InvalidDataException("Invalid scaled peak.");
                            left[target + i] = l;
                            right[target + i] = r;
                        }
                        long frames = (long)count * stride;
                        position += frames;
                        Interlocked.Add(ref reused, frames);
                    }
                }
                Raw(end);
            }
            return new WaveformData(left, right, timeline.SampleRate, total, 0, stride);
        }
        finally { ArrayPool<float>.Shared.Return(buffer, clearArray: true); }
    }
}
