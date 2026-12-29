using System.Buffers.Binary;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio;

public static class FlacExportService
{
    public static Task<long> ExportAsync(RecordingSession session, AudioTimeline timeline, WavEncoding format,
        int compression, string destination, bool overwrite = false, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (format is not (WavEncoding.Pcm16 or WavEncoding.Pcm24))
            throw new ArgumentException("Choose 16-bit or 24-bit PCM for FLAC.", nameof(format));
        if (compression is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(compression));
        if (timeline.TotalFrames >= (1L << 36)) throw new InvalidDataException("Recording exceeds FLAC frame count.");
        return FfmpegExport.RunAsync(session, timeline, destination, overwrite, progress,
            cancellationToken, 0, format, compression);
    }

    // Read the native FLAC STREAMINFO block before replacing an existing export.
    internal static void Validate(string path, AudioTimeline timeline, WavEncoding format)
    {
        using var input = File.OpenRead(path);
        Span<byte> header = stackalloc byte[42];
        input.ReadExactly(header);
        if (!header[..4].SequenceEqual("fLaC"u8) || (header[4] & 127) != 0 ||
            header[5] != 0 || header[6] != 0 || header[7] != 34 || input.Length <= 42)
            throw new InvalidDataException("Missing FLAC stream information.");
        ulong info = BinaryPrimitives.ReadUInt64BigEndian(header[18..26]);
        int rate = (int)(info >> 44);
        int channels = 1 + (int)((info >> 41) & 7);
        int bits = 1 + (int)((info >> 36) & 31);
        long frames = (long)(info & ((1UL << 36) - 1));
        if (rate != timeline.SampleRate || channels != timeline.Channels ||
            bits != (int)format || frames != timeline.TotalFrames)
            throw new InvalidDataException("FLAC sample rate, channels, bit depth or duration did not match the selection.");
    }
}
