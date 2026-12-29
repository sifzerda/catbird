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
        string target = ExportDestination.Resolve(session, destination, ".wav");

        return Task.Run(() =>
        {
            string temp = ExportDestination.Prepare(target, overwrite, cancellationToken);
            using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(source, owner, id));

            bool created = false;
            try
            {
                long over;
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    131072, FileOptions.SequentialScan))
                {
                    created = true;
                    WriteHeader(file, timeline, layout, encoding);
                    over = ExportSampleWriter.Write(reader, file, encoding, progress, cancellationToken);
                    if ((layout.DataBytes & 1) != 0) file.WriteByte(0);
                    if (file.Position != layout.FileBytes) throw new InvalidDataException("Incomplete WAV output.");
                    file.Flush(true);
                }
                ExportDestination.Publish(temp, target, overwrite, cancellationToken);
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
}
