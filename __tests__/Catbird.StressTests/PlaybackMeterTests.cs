using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunPlaybackMeterTests()
    {
        Run("Playback meters reflect edited mono audio after volume", () =>
        {
            var s = CreatePlaybackTestSession();
            var timeline = new AudioTimeline(48000, 1, [new AudioSegment(s.Id, 0, 4, 4)]);
            using var p = new SessionWaveProvider(s, timeline) { Volume = .5f };
            var samples = ReadPlaybackSamples(p, 4);
            var m = p.OutputMeter.Read();
            Check(Math.Abs(m.Left - .8f) < .00001f && m.Left == m.Right && m.Left == samples[3],
                "Meter did not follow mono post-gain audio.");
            Check(!m.LeftClip && !m.RightClip, "Pre-volume clip leaked into output.");
        });

        Run("Playback meters distinguish stereo peaks and reset on seek", () =>
        {
            var meta = new RecordingSessionMetadata { Channels = 2, SampleRate = 48000, FrameCount = 2 };
            string folder = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N"))).FullName;
            var s = new RecordingSession(meta, folder);
            using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, 2)))
                writer.Write(new float[] { -.75f, .125f, .25f, -1f });
            using var p = new SessionWaveProvider(s);
            ReadPlaybackSamples(p, 2);
            ReadPlaybackSamples(p, 2);
            var m = p.OutputMeter.Read();
            Check(m.Left == .75f && m.Right == 1 && !m.LeftClip && m.RightClip, "Stereo peak mismatch.");
            var held = p.OutputMeter.Read();
            Check(held.Left == 0 && held.Right == 0 && held.RightClip, "Peak or clip hold mismatch.");
            p.Seek(0L);
            Check(!p.OutputMeter.Read().RightClip, "Seek retained a clip warning.");
        });

        Run("Muted playback produces silent samples and meters", () =>
        {
            using var p = new SessionWaveProvider(CreatePlaybackTestSession()) { Volume = 0 };
            var samples = ReadPlaybackSamples(p, 4);
            var m = p.OutputMeter.Read();
            Check(samples.All(x => x == 0) && m.Left == 0 && m.Right == 0, "Mute failed.");
        });

        Run("Looped selection excludes outside peaks", () =>
        {
            using var p = new SessionWaveProvider(CreatePlaybackTestSession()) { LoopEnabled = true };
            p.SetPlaybackRange(0, 2);
            ReadPlaybackSamples(p, 8);
            Check(Math.Abs(p.OutputMeter.Read().Left - .2f) < .00001f, "Peak outside loop.");
        });
    }
}
