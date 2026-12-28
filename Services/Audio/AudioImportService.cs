using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Catbird.Models;

namespace Catbird.Services.Audio;

public static class AudioImportService
{
    public const string Patterns = "*.wav;*.mp3;*.flac;*.aac;*.m4a;*.wma;*.ogg;*.opus;*.aif;*.aiff";

    public static async Task<RecordingSession> ImportAsync(string source, string root, CancellationToken token = default, IProgress<int>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        source = Path.GetFullPath(source);
        string demux = Path.GetExtension(source).ToLowerInvariant() switch
        {
            ".wav" => "wav", ".mp3" => "mp3", ".flac" => "flac", ".aac" => "aac",
            ".m4a" => "mov", ".wma" => "asf", ".ogg" or ".opus" => "ogg",
            ".aif" or ".aiff" => "aiff", _ => throw new NotSupportedException("Unsupported audio extension.")
        };
        using var original = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var ffmpeg = Mp3ExportService.FindEncoder() ?? throw new FileNotFoundException("Install FFmpeg and restart Catbird.");
        string probe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, "ffprobe.exe");
        if (!File.Exists(probe)) throw new FileNotFoundException("Audio import requires ffprobe.exe next to ffmpeg.exe.");

        string[] input = ["-v", "error", "-protocol_whitelist", "file", "-f", demux, "-i", source];
        using var result = new MemoryStream();
        await RunAsync(probe, [.. input, "-select_streams", "a:0", "-show_entries",
            "stream=channels,sample_rate,duration", "-of", "json"], result, token).ConfigureAwait(false);
        using var json = JsonDocument.Parse(result.ToArray());
        var streams = json.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() == 0) throw new InvalidDataException("No audio stream found.");
        int channels = streams[0].GetProperty("channels").GetInt32();
        if (channels < 1 || !int.TryParse(streams[0].GetProperty("sample_rate").GetString(), out int rate) || rate <= 0)
            throw new InvalidDataException("Invalid audio format.");
        var meta = new RecordingSessionMetadata
        {
            Name = Path.GetFileNameWithoutExtension(source), HasUnsavedChanges = true,
            Channels = Math.Min(channels, 2), BitsPerSample = 32,
            SampleRate = rate is 44100 or 48000 or 88200 or 96000 or 192000 ? rate : 48000
        };
        double expected = 0;
        if (streams[0].TryGetProperty("duration", out var duration) &&
            double.TryParse(duration.ToString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double seconds) &&
            double.IsFinite(seconds) && seconds > 0)
            expected = seconds * meta.SampleRate * meta.Channels * sizeof(float);
        Directory.CreateDirectory(root);
        string folder = Path.Combine(root, meta.Id.ToString("N"));
        string temp = folder + ".importing";
        try
        {
            await using (var pcm = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                await RunAsync(ffmpeg, ["-nostdin", "-xerror", .. input, "-map", "0:a:0", "-ac",
                    meta.Channels.ToString(), "-ar", meta.SampleRate.ToString(), "-c:a", "pcm_f32le",
                    "-f", "f32le", "pipe:1"], pcm, token, progress, expected).ConfigureAwait(false);
                int frameBytes = meta.Channels * sizeof(float);
                if (pcm.Length == 0 || pcm.Length % frameBytes != 0) throw new InvalidDataException("Incomplete audio.");
                meta.FrameCount = pcm.Length / frameBytes;
            }
            token.ThrowIfCancellationRequested();
            var session = new RecordingSession(meta, folder);
            Directory.CreateDirectory(folder);
            File.Move(temp, session.AudioPath);
            return session;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static async Task RunAsync(string executable, string[] args, Stream target, CancellationToken token,
        IProgress<int>? progress = null, double expected = 0)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start audio decoder.");
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        using var registration = token.Register(Stop);
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            var input = process.StandardOutput.BaseStream;
            if (progress == null || expected <= 0)
                await input.CopyToAsync(target, 131072, token).ConfigureAwait(false);
            else
            {
                byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(131072);
                try
                {
                    int last = -1;
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
                        if (read == 0) break;
                        await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                        int percent = (int)Math.Min(99, target.Position * 100.0 / expected);
                        if (percent > last) progress.Report(last = percent);
                    }
                }
                finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            string message = (await errors.ConfigureAwait(false)).Trim();
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                throw new InvalidDataException(message.Length == 0 ? "Unable to decode audio." : message[..Math.Min(400, message.Length)]);
        }
        finally { Stop(); }
    }
}
