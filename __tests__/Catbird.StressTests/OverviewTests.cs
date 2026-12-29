using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunOverviewTests()
    {
        static WaveformData ReadOverview(WaveformDataService service, RecordingSession session, AudioTimeline timeline)
            => service.LoadTimelineAsync(session, timeline).GetAwaiter().GetResult();

        static RecordingSession MakeStereo()
        {
            var metadata = new RecordingSessionMetadata
            {
                Name = "Overview", SampleRate = 48000, Channels = 2, FrameCount = 524288
            };
            var directory = Directory.CreateDirectory(Path.Combine(TestDirectory, metadata.Id.ToString("N")));
            var session = new RecordingSession(metadata, directory.FullName);
            var format = new AudioFormat(48000, 2);
            using (var writer = new AudioFileWriter(session.AudioPath, format))
            {
                var block = new float[32768];
                for (int n = 0; n < 32; n++)
                {
                    for (int i = 0; i < 16384; i++)
                    {
                        int f = n * 16384 + i;
                        block[2*i] = f % 257 / 512f - .25f;
                        block[2*i+1] = .125f - (f % 227) / 512f;
                    }
                    writer.Write(block);
                }
            }
            new WaveformPyramidService().Generate(session.AudioPath, session.PeaksPath, format);
            return session;
        }

        Run("Whole gain reads peaks without scanning PCM", () =>
        {
            var s = MakeStereo();
            var service = new WaveformDataService();
            var timeline = new AudioTimeline(48000, 2, [new AudioSegment(s.Id, 0, s.FrameCount, 2)]);
            var data = ReadOverview(service, s, timeline);
            Check(service.ReusedPeakFrames == s.FrameCount && service.ScannedTimelineFrames == 0,
                "Expected every full block to use cached peaks.");
            CheckSample(data.LeftChannel[0], -.5f);
            CheckSample(data.RightChannel[1], .25f);
        });

        Run("Unaligned gain boundaries match direct stereo scan", () =>
        {
            var s = MakeStereo();
            var timeline = new AudioTimeline(48000, 2, [
                new AudioSegment(s.Id, 0, 4097),
                new AudioSegment(s.Id, 4097, 6026, 1.75),
                new AudioSegment(s.Id, 10123, s.FrameCount - 10123, .375)]);
            var service = new WaveformDataService();
            var fast = ReadOverview(service, s, timeline);
            Check(service.ScannedTimelineFrames == 512 && service.ReusedPeakFrames == s.FrameCount - 512,
                "Expected only the two split buckets to be scanned.");
            File.Delete(s.PeaksPath);
            var fallback = new WaveformDataService();
            var raw = ReadOverview(fallback, s, timeline);
            Check(fallback.ScannedTimelineFrames == s.FrameCount, "Missing cache fallback failed.");
            Check(raw.LeftChannel.SequenceEqual(fast.LeftChannel) && raw.RightChannel.SequenceEqual(fast.RightChannel),
                "Cached extrema differed from direct scan.");
        });

        Run("Undo cache isolates returned arrays", () =>
        {
            var s = CreatePlaybackTestSession();
            var service = new WaveformDataService();
            var timeline = AudioTimeline.FromRecording(s.Id, 4, 48000, 1);
            var first = ReadOverview(service, s, timeline);
            first.LeftChannel[0] = 1;
            var again = ReadOverview(service, s, timeline);
            CheckSample(again.LeftChannel[0], .1f);
            Check(service.EditedOverviewCacheHits == 1 && service.ScannedTimelineFrames == 4,
                "Expected one cache hit.");
        });

        Run("Changed source invalidates cached overview", () =>
        {
            var s = CreatePlaybackTestSession();
            var service = new WaveformDataService();
            var timeline = AudioTimeline.FromRecording(s.Id, 4, 48000, 1);
            ReadOverview(service, s, timeline);
            var stamp = File.GetLastWriteTimeUtc(s.AudioPath);
            using (var file = File.OpenWrite(s.AudioPath)) file.Write(BitConverter.GetBytes(-.9f));
            File.SetLastWriteTimeUtc(s.AudioPath, stamp.AddSeconds(10));
            var changed = ReadOverview(service, s, timeline);
            CheckSample(changed.LeftChannel[0], -.9f);
            Check(service.EditedOverviewCacheHits == 0, "Stale peak returned.");
        });

        Run("Bounded overview eviction", () =>
        {
            var s = CreatePlaybackTestSession();
            var service = new WaveformDataService();
            var timelines = Enumerable.Range(1, 5).Select(n =>
                new AudioTimeline(48000, 1, [new AudioSegment(s.Id, 0, 4, n)])).ToArray();
            foreach (var timeline in timelines) ReadOverview(service, s, timeline);
            ReadOverview(service, s, timelines[0]);
            Check(service.EditedOverviewCacheHits == 0 && service.ScannedTimelineFrames == 24,
                "Oldest overview should be evicted.");
            GC.KeepAlive(timelines);
        });

        Run("Offset trim excludes removed peaks", () =>
        {
            var s = MakeStereo();
            var timeline = new AudioTimeline(48000, 2, [new AudioSegment(s.Id, 1, 4)]);
            var data = ReadOverview(new WaveformDataService(), s, timeline);
            Check(data.TotalFrames == 4 && data.PeakCount == 8, "Trim boundaries changed.");
            CheckSample(data.LeftChannel[0], 1f / 512 - .25f);
            CheckSample(data.LeftChannel[7], 4f / 512 - .25f);
        });
    }
}
