using System.IO;
using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Editing;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunNormaliseTests()
    {
        Run("Normalise linked stereo using right peak", () =>
        {
            var metadata = new RecordingSessionMetadata
            {
                Name = "Stereo peak", SampleRate = 48000, Channels = 2, BitsPerSample = 32, FrameCount = 2
            };
            var dir = Directory.CreateDirectory(Path.Combine(TestDirectory, metadata.Id.ToString("N")));
            var s = new RecordingSession(metadata, dir.FullName);
            using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, 2)))
                writer.Write(new float[] { 0.25f, -0.5f, -0.125f, 0.1f });
            var state = new SessionEditManager().GetOrCreate(s);
            var service = new AudioAnalysisService();
            var analysis = service.AnalyseTimelineAsync(s, state.Timeline).GetAwaiter().GetResult();
            GainEdit.Normalise(state, default, 0, analysis.Peak, -1);
            var after = service.AnalyseTimelineAsync(s, state.Timeline).GetAwaiter().GetResult();
            Check(Math.Abs(after.PeakDb + 1) < 0.00001, "Wrong stereo peak.");
            CheckSample(after.LeftPeak, after.RightPeak / 2);
            Check(after.ClippedSamples == 0, "Unexpected clipping.");
        });

        Run("Normalise region preserves outside samples", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var bytes = File.ReadAllBytes(s.AudioPath);
            var range = new AudioEditRange(1, 3);
            var region = state.Timeline.Slice(range);
            var levels = new AudioAnalysisService().AnalyseTimelineAsync(s, region).GetAwaiter().GetResult();
            GainEdit.Normalise(state, range, 2, levels.Peak, -12);
            using var reader = new AudioTimelineReader(state.Timeline, _ => s.AudioPath);
            float[] samples = new float[4];
            Check(reader.Read(samples.AsSpan()) == 4, "Short read.");
            CheckSample(samples[0], 0.1f);
            CheckSample(samples[2], (float)Math.Pow(10, -12.0 / 20));
            CheckSample(samples[3], 0.4f);
            Check(bytes.SequenceEqual(File.ReadAllBytes(s.AudioPath)), "Source modified.");
        });

        Run("Normalise after gain and restart", () =>
        {
            var s = CreatePlaybackTestSession();
            var state = new SessionEditManager().GetOrCreate(s);
            var range = new AudioEditRange(1, 3);
            GainEdit.Apply(state, range, 1, 0.3, 6);
            var service = new AudioAnalysisService();
            var peak = service.AnalyseTimelineAsync(s, state.Timeline.Slice(range)).GetAwaiter().GetResult().Peak;
            GainEdit.Normalise(state, range, 2, peak, -3);
            var copy = new SessionEditManager().GetOrCreate(s);
            Check(copy.UndoCount == 2 && copy.Undo(), "Undo history lost.");
            Check(copy.History.Current.Selection == range && copy.History.Current.CursorFrame == 2, "View lost.");
            Check(copy.Redo(), "Redo failed.");
            var final = service.AnalyseTimelineAsync(s, copy.Timeline.Slice(range)).GetAwaiter().GetResult();
            Check(Math.Abs(final.PeakDb + 3) < 0.00001, "Edited peak changed.");
        });

        Run("Repeated normalisation is a no-op", () =>
        {
            var state = new SessionEditState(Guid.NewGuid(), 4, 48000, 1);
            GainEdit.Normalise(state, default, 0, (float)Math.Pow(10, -0.05), -1);
            Check(!state.CanUndo && state.IsOriginal, "Duplicate edit created.");
        });

        Run("Normalise rejects silence and invalid targets", () =>
        {
            int rejected = 0;
            foreach (double target in new[] { -61, 0, 1, double.NaN, double.PositiveInfinity })
            {
                try { GainEdit.NormalisationDb(0.5, target); }
                catch (ArgumentOutOfRangeException) { rejected++; }
            }
            try { GainEdit.NormalisationDb(0, -1); }
            catch (InvalidOperationException) { rejected++; }
            Check(rejected == 6, "Invalid input accepted.");
        });

        Run("Normalise very quiet and over-range recordings", () =>
        {
            foreach (double peak in new[] { 0.00001, 1.3 })
            {
                var state = new SessionEditState(Guid.NewGuid(), 4, 48000, 2);
                GainEdit.Normalise(state, default, 0, peak, -0.1);
                double result = state.Timeline.Segments.Single().Gain * peak;
                Check(Math.Abs(20 * Math.Log10(result) + 0.1) < 1e-8, "Target missed.");
            }
        });
    }
}
