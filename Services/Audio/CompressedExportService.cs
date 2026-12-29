using System.Globalization;
using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;

namespace Catbird.Services.Audio;

public enum CompressedFormat { Aac, M4a, Wma }

public static class CompressedExportService
{
    private static readonly IReadOnlyList<int> Standard = Array.AsReadOnly(new[] { 96, 128, 160, 192 });
    private static readonly IReadOnlyList<int> StereoAac = Array.AsReadOnly(new[] { 96, 128, 160, 192, 256, 320 });

    public static IReadOnlyList<int> Bitrates(CompressedFormat format, int channels)
    {
        if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format));
        if (channels is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(channels));
        return format != CompressedFormat.Wma && channels == 2 ? StereoAac : Standard;
    }

    public static int DefaultBitrate(CompressedFormat format, int channels) =>
        channels == 1 ? 128 : format == CompressedFormat.Wma ? 192 : 256;

    public static int OutputRate(int input) => input is 44100 or 88200 or 176400 ? 44100 : 48000;

    public static string Extension(CompressedFormat format) => format switch
    {
        CompressedFormat.Aac => ".aac",
        CompressedFormat.M4a => ".m4a",
        CompressedFormat.Wma => ".wma",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static Task<long> ExportAsync(RecordingSession session, AudioTimeline timeline,
        CompressedFormat format, int kbps, string destination, bool overwrite = false,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!Bitrates(format, timeline.Channels).Contains(kbps))
            throw new ArgumentOutOfRangeException(nameof(kbps), "Unsupported bitrate for this audio format.");
        return FfmpegExport.RunAsync(session, timeline, destination, overwrite, progress,
            cancellationToken, kbps, null, 0, format);
    }

    internal static string[] Arguments(CompressedFormat format, int kbps, int sampleRate)
    {
        string muxer = format switch
        {
            CompressedFormat.Aac => "adts",
            CompressedFormat.M4a => "ipod",
            CompressedFormat.Wma => "asf",
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        string rate = OutputRate(sampleRate).ToString(CultureInfo.InvariantCulture);
        // Flush the final WMA frame even for selections shorter than one codec block.
        if (format == CompressedFormat.Wma)
            return ["-af", $"aresample={rate},apad=pad_len=2048", "-c:a", "wmav2",
                "-b:a", kbps.ToString(CultureInfo.InvariantCulture) + "k", "-ar", rate, "-f", muxer];
        return ["-c:a", "aac",
            "-b:a", kbps.ToString(CultureInfo.InvariantCulture) + "k",
            "-ar", OutputRate(sampleRate).ToString(CultureInfo.InvariantCulture), "-f", muxer];
    }

    internal static void Validate(string file, CompressedFormat format)
    {
        using var input = File.OpenRead(file);
        Span<byte> header = stackalloc byte[12];
        input.ReadExactly(header);
        bool valid = format switch
        {
            CompressedFormat.Aac => header[0] == 0xff && (header[1] & 0xf6) == 0xf0,
            CompressedFormat.M4a => header[4..8].SequenceEqual("ftyp"u8),
            CompressedFormat.Wma => header[0] == 0x30 && header[1] == 0x26 &&
                header[2] == 0xb2 && header[3] == 0x75,
            _ => false
        };
        if (!valid) throw new InvalidDataException("Unexpected audio container. Existing destination preserved.");
    }
}
