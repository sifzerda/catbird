using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;

namespace Catbird.Services.Audio;

internal static class FfmpegExport
{
    internal static Task<long> RunAsync(RecordingSession session, AudioTimeline timeline,
        string destination, bool overwrite, IProgress<int>? progress, CancellationToken cancellationToken,
        int kbps, WavEncoding? flac, int compression, CompressedFormat? extra = null)
    {
        if (session.IsRecording || session.RequiresRecovery || session.BitsPerSample != 32 ||
            timeline.IsEmpty || session.SampleRate != timeline.SampleRate || session.Channels != timeline.Channels)
            throw new InvalidOperationException("Select a non-empty recording ready for export.");
        string extension = extra.HasValue ? CompressedExportService.Extension(extra.Value)
            : flac.HasValue ? ".flac" : ".mp3";
        var target = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(target), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose a filename ending in {extension}.");
        if (target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(session.SessionDirectory)) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a folder outside Catbird session storage.");
        var source = session.AudioPath;
        var owner = session.Id;
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!overwrite && File.Exists(target)) throw new IOException("Destination already exists.");
            string encoder = Mp3ExportService.FindEncoder() ?? throw new FileNotFoundException(
                "FFmpeg was not found. Install Gyan.FFmpeg using WinGet and restart Catbird.");
            using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(source, owner, id));
            string temp = Path.Combine(Path.GetDirectoryName(target)!, $".catbird-{Guid.NewGuid():N}.tmp");
            try
            {
                long over = Encode(reader, encoder, temp, kbps, flac, compression, extra, progress, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (flac.HasValue) FlacExportService.Validate(temp, timeline, flac.Value);
                else if (extra.HasValue) CompressedExportService.Validate(temp, extra.Value);
                else if (new FileInfo(temp).Length < 4) throw new InvalidDataException("Empty MP3 output.");
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temp, target, overwrite);
                return over;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }, cancellationToken);
    }

    private static long Encode(AudioTimelineReader reader, string encoder, string temp, int kbps, WavEncoding? flac, int compression,
        CompressedFormat? extra, IProgress<int>? progress, CancellationToken token)
    {
        var start = new ProcessStartInfo(encoder)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false)
        };
        var culture = CultureInfo.InvariantCulture;
        string inputFormat = flac switch
        {
            WavEncoding.Pcm16 => "s16le",
            WavEncoding.Pcm24 => "s24le",
            _ => "f32le"
        };
        string[] encoding = extra.HasValue
            ? CompressedExportService.Arguments(extra.Value, kbps, reader.SampleRate)
            : flac.HasValue
            ? ["-c:a", "flac", "-frame_size:a", "4096", "-compression_level", compression.ToString(culture),
               "-sample_fmt", flac == WavEncoding.Pcm16 ? "s16" : "s32", "-f", "flac"]
            : ["-c:a", "libmp3lame", "-b:a", kbps.ToString(culture) + "k",
               "-ar", Mp3ExportService.OutputRate(reader.SampleRate).ToString(culture),
               "-write_xing", "1", "-f", "mp3"];
        foreach (var arg in new[] { "-hide_banner", "-loglevel", "error", "-nostdin", "-n",
            "-f", inputFormat, "-ar", reader.SampleRate.ToString(culture), "-ac", reader.Channels.ToString(culture),
            "-i", "pipe:0", "-map", "0:a:0" })
            start.ArgumentList.Add(arg);
        foreach (string arg in encoding) start.ArgumentList.Add(arg);
        start.ArgumentList.Add(temp);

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
            IOException? pipeFailure = null;
            try
            {
                using var input = process.StandardInput;
                var pipe = input.BaseStream;
                over = flac.HasValue
                    ? WavExportService.WriteSamples(reader, pipe, flac.Value, progress, token)
                    : WriteFloat(reader, pipe, progress, token);
            }
            catch (IOException ex) { pipeFailure = ex; }
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            string error = errors.GetAwaiter().GetResult().Trim();
            if (process.ExitCode != 0)
                throw new IOException(error.Length == 0 ? "FFmpeg could not encode the audio." :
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

    private static long WriteFloat(AudioTimelineReader reader, Stream pipe, IProgress<int>? progress,
        CancellationToken token)
    {
        long over = 0;
        var samples = new float[32768];
        var timer = Stopwatch.StartNew();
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
        return over;
    }
}
