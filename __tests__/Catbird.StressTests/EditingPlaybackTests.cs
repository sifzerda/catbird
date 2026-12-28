using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunEditingPlaybackTests()
    {
        Run("Timeline original audio playback", TestTimelineOriginalPlayback);
        Run("Timeline amplification", TestTimelineAmplification);
        Run("Timeline attenuation", TestTimelineAttenuation);
        Run("Timeline silence", TestTimelineSilence);
        Run("Timeline segment boundaries", TestTimelineBoundaries);
        Run("Timeline deletion playback", TestTimelineDeletionPlayback);
        Run("Timeline seeking", TestTimelineSeeking);
        Run("Edited selection looping", TestEditedSelectionLooping);
        Run("Original audio preservation", TestOriginalAudioPreservation);
    }

    // Read floating-point samples from a playback provider

    private static float[] ReadPlaybackSamples(SessionWaveProvider provider, int sampleCount)
    {
        float[] samples = new float[sampleCount];

        int bytesRead = provider.Read(MemoryMarshal.AsBytes(samples.AsSpan()));

        Check(bytesRead == sampleCount * sizeof(float), "Incorrect playback sample count.");

        return samples;
    }

    private static void CheckSample(float actual, float expected)
    {
        Check(Math.Abs(actual - expected) < 0.00001f, $"Expected {expected}, received {actual}.");
    }

    // Unedited playback

    private static void TestTimelineOriginalPlayback()
    {
        var session = CreatePlaybackTestSession();

        var timeline = AudioTimeline.FromRecording(session.Id, 4, 48000, 1);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 4);

        CheckSample(samples[0], 0.1f);
        CheckSample(samples[1], 0.2f);
        CheckSample(samples[2], 0.3f);
        CheckSample(samples[3], 0.4f);
    }

    // Amplification

    private static void TestTimelineAmplification()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1, [new AudioSegment(session.Id, 0, 4, 2.0)]);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 4);

        CheckSample(samples[0], 0.2f);
        CheckSample(samples[1], 0.4f);
        CheckSample(samples[2], 0.6f);
        CheckSample(samples[3], 0.8f);
    }

    // Attenuation

    private static void TestTimelineAttenuation()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1, [new AudioSegment(session.Id, 0, 4, 0.5)]);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 4);

        CheckSample(samples[0], 0.05f);
        CheckSample(samples[1], 0.10f);
        CheckSample(samples[2], 0.15f);
        CheckSample(samples[3], 0.20f);
    }

    // Silent audio segment

    private static void TestTimelineSilence()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1, [new AudioSegment(session.Id, 0, 4, 0)]);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 4);

        Check(samples.All(sample => sample == 0), "Silent segment produced non-zero audio.");
    }

    // Read across multiple gain boundaries

    private static void TestTimelineBoundaries()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1,
            [
                new AudioSegment(session.Id, 0, 1),
                new AudioSegment(session.Id, 1, 2, 2.0),
                new AudioSegment(session.Id, 3, 1)
            ]);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 4);

        CheckSample(samples[0], 0.1f);
        CheckSample(samples[1], 0.4f);
        CheckSample(samples[2], 0.6f);
        CheckSample(samples[3], 0.4f);
    }

    // Deleted audio must not be played

    private static void TestTimelineDeletionPlayback()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1,
            [
                new AudioSegment(session.Id, 0, 1),
                new AudioSegment(session.Id, 3, 1)
            ]);

        using var provider = new SessionWaveProvider(session, timeline);

        var samples = ReadPlaybackSamples(provider, 2);

        CheckSample(samples[0], 0.1f);
        CheckSample(samples[1], 0.4f);

        Check(provider.TotalFrames == 2, "Deleted frames remain in the playback timeline.");
    }

    // Seek to an edited region

    private static void TestTimelineSeeking()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1,
            [
                new AudioSegment(session.Id, 0, 2),
                new AudioSegment(session.Id, 2, 2, 2.0)
            ]);

        using var reader = new AudioTimelineReader(timeline, _ => session.AudioPath);

        reader.Seek(2);

        float[] samples = new float[2];

        int count = reader.Read(samples);

        Check(count == 2, "Incorrect seek read length.");

        CheckSample(samples[0], 0.6f);
        CheckSample(samples[1], 0.8f);

        Check(reader.EndOfStream, "Reader should have reached the end.");
    }

    // Loop an amplified selection

    private static void TestEditedSelectionLooping()
    {
        var session = CreatePlaybackTestSession();

        var timeline = new AudioTimeline(48000, 1, [new AudioSegment(session.Id, 0, 4, 2.0)]);

        using var provider = new SessionWaveProvider(session, timeline);

        provider.SetPlaybackRange(1, 3);

        provider.LoopEnabled = true;

        var samples = ReadPlaybackSamples(provider, 8);

        for (int i = 0; i < samples.Length; i++)
        {
            float expected = i % 2 == 0 ? 0.4f : 0.6f;

            CheckSample(samples[i], expected);
        }
    }

    // Ensure playback gain never changes the original recording

    private static void TestOriginalAudioPreservation()
    {
        var session = CreatePlaybackTestSession();

        byte[] original = File.ReadAllBytes(session.AudioPath);

        var timeline = new AudioTimeline(48000, 1, [new AudioSegment(session.Id, 0, 4, 2.0)]);

        using (var provider = new SessionWaveProvider(session, timeline))
        {
            ReadPlaybackSamples(provider, 4);
        }

        byte[] after = File.ReadAllBytes(session.AudioPath);

        Check(original.SequenceEqual(after), "Editing-aware playback modified the original audio.");
    }
}