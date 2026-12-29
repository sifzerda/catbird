using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    // Original recording analysis

    private static void TestOriginalAudioAnalysis()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var result = service.AnalyseAsync(session)
            .GetAwaiter().GetResult();

        Check(result.FrameCount == 4,
            "Original frame count mismatch.");

        Check(Math.Abs(result.LeftPeak - 0.4) < 0.00001,
            "Original peak mismatch.");

        Check(result.ClippedSamples == 0,
            "Unexpected clipping.");
    }

    // Amplified recording analysis

    private static void TestAmplifiedAudioAnalysis()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 2.0)]);

        var result = service.AnalyseTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(Math.Abs(result.LeftPeak - 0.8) < 0.00001,
            "Amplified peak mismatch.");

        Check(result.FrameCount == 4,
            "Amplification changed the duration.");

        Check(result.ClippedSamples == 0,
            "Unexpected clipping after amplification.");
    }

    // Reduced recording volume

    private static void TestAttenuatedAudioAnalysis()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 0.5)]);

        var result = service.AnalyseTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(Math.Abs(result.LeftPeak - 0.2) < 0.00001,
            "Attenuated peak mismatch.");
    }

    // Trimmed recording analysis

    private static void TestTrimmedAudioAnalysis()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 1, 2)]);

        var result = service.AnalyseTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(result.FrameCount == 2,
            "Trimmed frame count mismatch.");

        Check(Math.Abs(result.LeftPeak - 0.3) < 0.00001,
            "Trimmed peak mismatch.");
    }

    // Detect clipping introduced by amplification

    private static void TestEditedAudioClipping()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 4.0)]);

        var result = service.AnalyseTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(Math.Abs(result.LeftPeak - 1.6) < 0.00001,
            "Clipped peak mismatch.");

        Check(result.ClippedSamples == 2,
            "Incorrect clipped sample count.");
    }

    // Silent recording

    private static void TestSilentAudioAnalysis()
    {
        var session = CreatePlaybackTestSession();
        var service = new AudioAnalysisService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 0)]);

        var result = service.AnalyseTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(result.IsSilent,
            "Silent timeline was not detected.");

        Check(result.FrameCount == 4,
            "Silencing changed the duration.");

        Check(result.ClippedSamples == 0,
            "Silent timeline contains clipping.");
    }
}