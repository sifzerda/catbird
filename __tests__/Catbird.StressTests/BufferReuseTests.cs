using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunBufferReuseTests()
    {
        RunLivePeakRegressionTests();
        foreach (int channels in new[] { 1, 2 })
        {
            Run($"Waveform buffer boundaries and retained views ({channels} channels)", () =>
            {
                const int frames = 16387;
                var meta = new RecordingSessionMetadata { FrameCount = frames, Channels = channels, SampleRate = 48000 };
                var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N")));
                var session = new RecordingSession(meta, dir.FullName);
                var format = new AudioFormat(48000, channels);
                var samples = new float[frames * channels];
                for (int i = 0; i < frames; i++)
                {
                    samples[i * channels] = i / 32768f;
                    if (channels == 2) samples[i * channels + 1] = -samples[i * channels];
                }
                using (var writer = new AudioFileWriter(session.AudioPath, format)) writer.Write(samples);
                var service = new WaveformViewportService();
                var timeline = AudioTimeline.FromRecording(session.Id, frames, 48000, channels);
                var raw = service.LoadAsync(session.AudioPath, format, frames, 0, frames, 256, CancellationToken.None)
                    .GetAwaiter().GetResult() ?? throw new Exception("Missing raw viewport");
                var edited = service.LoadTimelineAsync(session, timeline, 0, frames, 256)
                    .GetAwaiter().GetResult() ?? throw new Exception("Missing timeline viewport");
                var tiny = service.LoadTimelineAsync(session, timeline, frames - 1, frames, 256)
                    .GetAwaiter().GetResult() ?? throw new Exception("Missing tail");
                Check(tiny.Count == 2 && tiny.LeftChannel[1] == samples[(frames - 1) * channels], "Tail bounds");
                foreach (var view in new[] { raw, edited })
                {
                    Check(view.Count == frames, "Viewport length");
                    for (int i = 0; i < frames; i++)
                        Check(view.LeftChannel[i] == samples[i * channels] &&
                            view.RightChannel[i] == samples[(i + 1) * channels - 1], "Sample mismatch");
                }
            });
        }
    }
}
