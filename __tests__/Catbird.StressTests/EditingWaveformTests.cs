using Catbird.Models.Editing;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    // Original waveform

    private static void TestTimelineWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = AudioTimeline.FromRecording(
            session.Id,
            session.FrameCount,
            session.SampleRate,
            session.Channels);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(result.TotalFrames == 4,
            "Waveform frame count mismatch.");

        Check(result.PeakCount == 8,
            "Waveform peak count mismatch.");

        Check(Math.Abs(result.MaximumAmplitude - 0.4) < 0.00001,
            "Waveform amplitude mismatch.");

        CheckSample(result.LeftChannel[0], 0.1f);
        CheckSample(result.LeftChannel[6], 0.4f);
    }

    // Amplified waveform

    private static void TestAmplifiedWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 2.0)]);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(Math.Abs(result.MaximumAmplitude - 0.8) < 0.00001,
            "Amplified waveform peak mismatch.");

        CheckSample(result.LeftChannel[0], 0.2f);
        CheckSample(result.LeftChannel[6], 0.8f);
    }

    // Reduced waveform volume

    private static void TestAttenuatedWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 0, 4, 0.5)]);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(Math.Abs(result.MaximumAmplitude - 0.2) < 0.00001,
            "Attenuated waveform peak mismatch.");

        CheckSample(result.LeftChannel[0], 0.05f);
    }

    // Trimmed waveform

    private static void TestTrimmedWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [new AudioSegment(session.Id, 1, 2)]);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(result.TotalFrames == 2,
            "Trimmed waveform duration mismatch.");

        Check(result.PeakCount == 4,
            "Trimmed waveform peak count mismatch.");

        CheckSample(result.LeftChannel[0], 0.2f);
        CheckSample(result.LeftChannel[2], 0.3f);
    }

    // Amplify only a selected region

    private static void TestPartialGainWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [
                new AudioSegment(session.Id, 0, 1),
                new AudioSegment(session.Id, 1, 2, 2.0),
                new AudioSegment(session.Id, 3, 1)
            ]);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        CheckSample(result.LeftChannel[0], 0.1f);
        CheckSample(result.LeftChannel[2], 0.4f);
        CheckSample(result.LeftChannel[4], 0.6f);
        CheckSample(result.LeftChannel[6], 0.4f);

        Check(Math.Abs(result.MaximumAmplitude - 0.6) < 0.00001,
            "Partial gain waveform mismatch.");
    }

    // Reordered waveform segments

    private static void TestReorderedWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = new AudioTimeline(
            session.SampleRate,
            session.Channels,
            [
                new AudioSegment(session.Id, 2, 2),
                new AudioSegment(session.Id, 0, 2)
            ]);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        CheckSample(result.LeftChannel[0], 0.3f);
        CheckSample(result.LeftChannel[2], 0.4f);
        CheckSample(result.LeftChannel[4], 0.1f);
        CheckSample(result.LeftChannel[6], 0.2f);
    }

    // Empty waveform after deleting all audio

    private static void TestEmptyTimelineWaveform()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = AudioTimeline.Empty(
            session.SampleRate,
            session.Channels);

        var result = service.LoadTimelineAsync(session, timeline)
            .GetAwaiter().GetResult();

        Check(result.TotalFrames == 0,
            "Empty waveform contains frames.");

        Check(result.PeakCount == 0,
            "Empty waveform contains peaks.");

        Check(result.MaximumAmplitude == 0,
            "Empty waveform has amplitude.");
    }

    // Cancel waveform generation

    private static void TestTimelineWaveformCancellation()
    {
        var session = CreatePlaybackTestSession();
        var service = new WaveformDataService();

        var timeline = AudioTimeline.FromRecording(
            session.Id,
            session.FrameCount,
            session.SampleRate,
            session.Channels);

        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        bool cancelled = false;

        try
        {
            service.LoadTimelineAsync(
                session,
                timeline,
                cancellation.Token)
                .GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        Check(cancelled,
            "Waveform cancellation was ignored.");
    }
}