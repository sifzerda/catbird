using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio.Editing;

internal static class ClipFiles
{
    internal static string Name(Guid id) => $"clip-{id:N}.pcm";

    internal static bool IsClip(string name) =>
        name.Length == 41 && name.StartsWith("clip-", StringComparison.Ordinal) &&
        name.EndsWith(".pcm", StringComparison.Ordinal) &&
        Guid.TryParseExact(name.Substring(5, 32), "N", out _);

    internal static string Resolve(string path, Guid owner, Guid id) =>
        owner == id ? path : Path.Combine(Path.GetDirectoryName(path)!, Name(id));

    internal static void Render(AudioTimeline clip, Guid source, string path, string output,
        int channels, int rate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long bytes = checked(ClipResampler.Length(clip.TotalFrames, clip.SampleRate, rate) * channels * sizeof(float));
        var drive = new DriveInfo(Path.GetPathRoot(output)!);
        if (drive.AvailableFreeSpace < bytes) throw new IOException("Insufficient disk space for the pasted audio.");
        using var reader = new AudioTimelineReader(clip, id => Resolve(path, source, id));
        var input = new float[16384 * clip.Channels];
        var converted = new float[16384 * channels];
        using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (rate != clip.SampleRate)
            ClipResampler.Write(reader, file, channels, rate, token);
        else while (!reader.EndOfStream)
        {
            token.ThrowIfCancellationRequested();
            int n = reader.Read(input.AsSpan());
            if (n <= 0) throw new EndOfStreamException();
            int frames = n / clip.Channels;
            for (int i = 0; i < frames; i++)
            {
                float l = input[i * clip.Channels];
                float r = input[(i + 1) * clip.Channels - 1];
                if (!float.IsFinite(l) || !float.IsFinite(r)) throw new InvalidDataException("Invalid audio.");
                if (channels == 1) converted[i] = clip.Channels == 1 ? l : l * .5f + r * .5f;
                else { converted[2 * i] = l; converted[2 * i + 1] = r; }
            }
            file.Write(MemoryMarshal.AsBytes(converted.AsSpan(0, frames * channels)));
        }
        if (file.Length != bytes) throw new InvalidDataException("Incomplete audio transfer.");
        file.Flush(true);
    }
}
