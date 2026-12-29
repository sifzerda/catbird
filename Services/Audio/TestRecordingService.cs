using Catbird.Models;

namespace Catbird.Services.Audio;

public sealed class TestRecordingService
{
    private const int ChunkFrames = 8192;

    public Task<long> GenerateAsync(RecordingSession session, int durationSeconds, CancellationToken cancellationToken = default)
    {
        if (durationSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));

        var format = new AudioFormat(session.SampleRate, session.Channels);

        string audioPath = session.AudioPath;

        int seed = session.Id.GetHashCode();

        return Task.Run(() => Generate(audioPath, format, durationSeconds, seed, cancellationToken), cancellationToken);
    }

    private static long Generate( string audioPath, AudioFormat format, int durationSeconds, int seed, CancellationToken cancellationToken)
    {
        using var writer = new AudioFileWriter(audioPath, format);

        Random random = new(seed);

        float[] buffer = new float[ChunkFrames * format.Channels];

        long totalFrames = checked((long)format.SampleRate * durationSeconds);

        double bpm = random.Next(75, 165);
        double beatDuration = 60.0 / bpm;
        double kickFrequency = random.Next(45, 75);
        double variation = 0.3 + random.NextDouble();

        long position = 0;

        while (position < totalFrames)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int frames = (int)Math.Min(ChunkFrames, totalFrames - position);

            for (int i = 0; i < frames; i++)
            {
                double time = (double)(position + i) / format.SampleRate;
                double beatPosition = time % beatDuration;
                double halfBeatPosition = time % (beatDuration / 2);

                int beat = (int)(time / beatDuration) % 4;

                double noise = random.NextDouble() * 2 - 1;

                double kick = 0;
                double snare = 0;

                if (beat == 0 || beat == 2)
                {
                    double phase = 2 * Math.PI * (kickFrequency * beatPosition + 2 * (1 - Math.Exp(-45 * beatPosition)));

                    kick = Math.Sin(phase) * Math.Exp(-15 * beatPosition) * 0.75;
                }

                if (beat == 1 || beat == 3)
                {
                    snare = noise * Math.Exp(-20 * beatPosition) * 0.65;
                }

                double hiHat = noise * Math.Exp(-65 * halfBeatPosition) * 0.18;

                double intensity = 0.7 + 0.3 * Math.Sin(time * variation);

                float left = (float)((kick + snare * 0.85 + hiHat) * intensity);
                float right = (float)((kick * 0.9 + snare + hiHat * 0.6) * intensity);

                int index = i * format.Channels;

                buffer[index] = left;

                if (format.Channels == 2)
                    buffer[index + 1] = right;
            }

            writer.Write(buffer.AsSpan(0, frames * format.Channels));

            position += frames;
        }

        writer.Flush(true);

        return writer.FramesWritten;
    }
}