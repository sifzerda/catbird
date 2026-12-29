using System.Diagnostics;
using System.Globalization;
using System.IO;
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
        string target = ExportDestination.Resolve(session, destination, extension);
        var source = session.AudioPath;
        var owner = session.Id;
        return Task.Run(() =>
        {
            string temp = ExportDestination.Prepare(target, overwrite, cancellationToken);
            string encoder = Mp3ExportService.FindEncoder() ?? throw new FileNotFoundException(
                "FFmpeg was not found. Install Gyan.FFmpeg using WinGet and restart Catbird.");
            using var reader = new AudioTimelineReader(timeline, id => ClipFiles.Resolve(source, owner, id));

            try
            {
                long over = Encode(reader, encoder, temp, kbps, flac, compression, extra, progress, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (flac.HasValue) FlacExportService.Validate(temp, timeline, flac.Value);
                else if (extra.HasValue) CompressedExportService.Validate(temp, extra.Value);
                else if (new FileInfo(temp).Length < 4) throw new InvalidDataException("Empty MP3 output.");
                ExportDestination.Publish(temp, target, overwrite, cancellationToken);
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
                over = ExportSampleWriter.Write(reader, pipe, flac ?? WavEncoding.Float32,
                    progress, token, clampFloat: !flac.HasValue);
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
}
