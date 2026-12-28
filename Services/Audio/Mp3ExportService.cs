using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

public static class Mp3ExportService
{
    public static IReadOnlyList<int> Bitrates { get; } =
        Array.AsReadOnly(new[] { 64, 96, 128, 160, 192, 224, 256, 320 });

    public static int OutputRate(int rate) => rate switch
    {
        32000 => 32000,
        44100 or 88200 or 176400 => 44100,
        _ => 48000
    };

    public static long EstimateBytes(TimeSpan duration, int kbps)
    {
        if (!Bitrates.Contains(kbps)) throw new ArgumentOutOfRangeException(nameof(kbps));
        return checked((long)Math.Ceiling(duration.TotalSeconds * kbps * 125.0));
    }

    public static string? FindEncoder()
    {
        var links = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Links");
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var dir in new[] { AppContext.BaseDirectory, links }.Concat(paths))
        {
            var full = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(full)) continue;
            var file = Path.Combine(full, "ffmpeg.exe");
            if (File.Exists(file)) return file;
        }
        return null;
    }

    public static Task<long> ExportAsync(RecordingSession session, AudioTimeline timeline,
        int kbps, string destination, bool overwrite = false, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (session.IsRecording || session.RequiresRecovery || session.BitsPerSample != 32 ||
            timeline.IsEmpty || session.SampleRate != timeline.SampleRate || session.Channels != timeline.Channels)
            throw new InvalidOperationException("Select a non-empty recording ready for export.");
        if (!Bitrates.Contains(kbps)) throw new ArgumentOutOfRangeException(nameof(kbps));
        var target = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(target), ".mp3", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a filename ending in .mp3.");
        if (target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(session.SessionDirectory)) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a folder outside Catbird session storage.");
        var source = session.AudioPath;
        var owner = session.Id;
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!overwrite && File.Exists(target)) throw new IOException("Destination already exists.");
            string encoder = FindEncoder() ?? throw new FileNotFoundException(
                "FFmpeg was not found. Install Gyan.FFmpeg using WinGet and restart Catbird.");
            using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(source, owner, id));
            string temp = Path.Combine(Path.GetDirectoryName(target)!, $".catbird-{Guid.NewGuid():N}.tmp");
            try
            {
                long over = Encode(reader, encoder, temp, kbps, progress, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (new FileInfo(temp).Length < 4) throw new InvalidDataException("Empty MP3 output.");
                File.Move(temp, target, overwrite);
                return over;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }, cancellationToken);
    }

    private static long Encode(AudioTimelineReader reader, string encoder, string temp, int kbps,
        IProgress<int>? progress, CancellationToken token)
    {
        var start = new ProcessStartInfo(encoder)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false)
        };
        var culture = CultureInfo.InvariantCulture;
        foreach (var arg in new[] { "-hide_banner", "-loglevel", "error", "-nostdin", "-n",
            "-f", "f32le", "-ar", reader.SampleRate.ToString(culture), "-ac", reader.Channels.ToString(culture),
            "-i", "pipe:0", "-map", "0:a:0", "-c:a", "libmp3lame", "-b:a", kbps.ToString(culture) + "k",
            "-ar", OutputRate(reader.SampleRate).ToString(culture), "-write_xing", "1", "-f", "mp3", temp })
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException("Could not start FFmpeg.");
        var errors = process.StandardError.ReadToEndAsync();
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        using var registration = token.Register(Stop);
        long over = 0;
        try
        {
            var samples = new float[32768];
            var timer = Stopwatch.StartNew();
            IOException? pipeFailure = null;
            try
            {
                using var input = process.StandardInput;
                var pipe = input.BaseStream;
                while (!reader.EndOfStream)
                {
                    token.ThrowIfCancellationRequested();
                    int n = reader.Read(samples.AsSpan());
                    if (n == 0) throw new EndOfStreamException("Unexpected end of edited audio.");
                    for (int i = 0; i < n; i++)
                    {
                        float v = samples[i];
                        if (!float.IsFinite(v)) throw new InvalidDataException("Invalid audio sample.");
                        if (Math.Abs(v) > 1) { samples[i] = Math.Clamp(v, -1f, 1f); over++; }
                    }
                    pipe.Write(MemoryMarshal.AsBytes(samples.AsSpan(0, n)));
                    if (timer.ElapsedMilliseconds >= 100)
                    {
                        progress?.Report(Math.Min(99, (int)(100.0 * reader.PositionFrames / reader.TotalFrames)));
                        timer.Restart();
                    }
                }
            }
            catch (IOException ex) { pipeFailure = ex; }
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            string error = errors.GetAwaiter().GetResult().Trim();
            if (process.ExitCode != 0)
                throw new IOException(error.Length == 0 ? "FFmpeg could not encode the MP3." :
                    error[..Math.Min(error.Length, 600)]);
            if (pipeFailure != null) throw new IOException("Unable to stream audio to FFmpeg.", pipeFailure);
            return over;
        }
        finally
        {
            Stop();
            process.WaitForExit();
        }
    }
}
