using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

public enum WavEncoding { Pcm16 = 16, Pcm24 = 24, Float32 = 32 }

public readonly record struct WavLayout(long DataBytes, long FileBytes, bool Rf64);
public readonly record struct WavResult(long Frames, long OverRange, WavLayout Layout);

public static class WavExportService
{
    public static WavLayout Describe(long frames, int channels, WavEncoding encoding)
    {
        if (frames <= 0 || channels is not (1 or 2) || !Enum.IsDefined(encoding))
            throw new ArgumentException("Select a non-empty mono or stereo recording and valid WAV encoding.");
        checked
        {
            long data = frames * channels * ((int)encoding / 8);
            long total = data + (data & 1) + (encoding == WavEncoding.Float32 ? 58 : 44);
            bool large = total - 8 >= uint.MaxValue;
            return new(data, total + (large ? 36 : 0), large);
        }
    }

    public static Task<WavResult> ExportAsync(RecordingSession session, AudioTimeline timeline,
        WavEncoding encoding, string destination, bool overwrite = false,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (session.IsRecording || session.RequiresRecovery || session.BitsPerSample != 32 ||
            session.Channels != timeline.Channels || session.SampleRate != timeline.SampleRate)
            throw new InvalidOperationException("The recording is not ready for export.");
        var layout = Describe(timeline.TotalFrames, timeline.Channels, encoding);
        var owner = session.Id;
        var source = session.AudioPath;
        string target = Path.GetFullPath(destination);
        string folder = Path.GetDirectoryName(target)!;
        if (!string.Equals(Path.GetExtension(target), ".wav", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a filename ending in .wav.");
        if (target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(session.SessionDirectory)) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Export outside the recording's internal session directory.");

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!overwrite && File.Exists(target)) throw new IOException("The destination already exists.");
            using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(source, owner, id));
            string temp = Path.Combine(folder, $".catbird-{Guid.NewGuid():N}.tmp");
            bool created = false;
            try
            {
                long over;
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    131072, FileOptions.SequentialScan))
                {
                    created = true;
                    WriteHeader(file, timeline, layout, encoding);
                    over = WriteSamples(reader, file, encoding, progress, cancellationToken);
                    if ((layout.DataBytes & 1) != 0) file.WriteByte(0);
                    if (file.Position != layout.FileBytes) throw new InvalidDataException("Incomplete WAV output.");
                    file.Flush(true);
                }
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temp, target, overwrite);
                created = false;
                return new WavResult(timeline.TotalFrames, over, layout);
            }
            finally
            {
                if (created) File.Delete(temp);
            }
        }, cancellationToken);
    }

    private static void WriteHeader(Stream file, AudioTimeline timeline, WavLayout layout, WavEncoding encoding)
    {
        using var writer = new BinaryWriter(file, System.Text.Encoding.ASCII, leaveOpen: true);
        bool floating = encoding == WavEncoding.Float32;
        int stride = timeline.Channels * ((int)encoding / 8);
        if (layout.Rf64) writer.Write("RF64"u8);
        else writer.Write("RIFF"u8);
        writer.Write(layout.Rf64 ? uint.MaxValue : checked((uint)(layout.FileBytes - 8)));
        writer.Write("WAVE"u8);
        if (layout.Rf64)
        {
            writer.Write("ds64"u8);
            writer.Write(28);
            writer.Write(layout.FileBytes - 8);
            writer.Write(layout.DataBytes);
            writer.Write(timeline.TotalFrames);
            writer.Write(0);
        }
        writer.Write("fmt "u8);
        writer.Write(floating ? 18 : 16);
        writer.Write((ushort)(floating ? 3 : 1));
        writer.Write((ushort)timeline.Channels);
        writer.Write(timeline.SampleRate);
        writer.Write(checked(timeline.SampleRate * stride));
        writer.Write((ushort)stride);
        writer.Write((ushort)encoding);
        if (floating)
        {
            writer.Write((ushort)0);
            writer.Write("fact"u8);
            writer.Write(4);
            writer.Write((uint)Math.Min(timeline.TotalFrames, (long)uint.MaxValue));
        }
        writer.Write("data"u8);
        writer.Write(layout.Rf64 ? uint.MaxValue : checked((uint)layout.DataBytes));
    }

    internal static long WriteSamples(AudioTimelineReader reader, Stream file, WavEncoding encoding,
        IProgress<int>? progress, CancellationToken token)
    {
        var samples = new float[32768];
        int bytes = (int)encoding / 8;
        var data = new byte[samples.Length * bytes];
        int scale = bytes == 2 ? 32768 : 8388608;
        long over = 0;
        var timer = Stopwatch.StartNew();
        while (!reader.EndOfStream)
        {
            token.ThrowIfCancellationRequested();
            int n = reader.Read(samples.AsSpan());
            if (n == 0) throw new EndOfStreamException("Audio ended before the last frame.");
            for (int i = 0, j = 0; i < n; i++, j += bytes)
            {
                float sample = samples[i];
                if (!float.IsFinite(sample)) throw new InvalidDataException("Invalid audio sample.");
                if (Math.Abs(sample) > 1) over++;
                if (bytes == 4)
                {
                    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(j, 4), sample);
                    continue;
                }
                int value = Math.Clamp((int)Math.Round(Math.Clamp(sample, -1f, 1f) * scale), -scale, scale - 1);
                data[j] = unchecked((byte)value);
                data[j + 1] = unchecked((byte)(value >> 8));
                if (bytes == 3) data[j + 2] = unchecked((byte)(value >> 16));
            }
            file.Write(data, 0, n * bytes);
            if (timer.ElapsedMilliseconds >= 100)
            {
                progress?.Report(Math.Min(99, (int)(100.0 * reader.PositionFrames / reader.TotalFrames)));
                timer.Restart();
            }
        }
        return over;
    }
}
