using Catbird.Models;

namespace Catbird.Utilities;

public static class DemoAudioGenerator
{
    public static AudioBuffer Generate(int sampleRate = 48000, int durationSeconds = 30)
    {
        int frameCount = checked(sampleRate * durationSeconds);

        float[] left = new float[frameCount];
        float[] right = new float[frameCount];

        Random random = new(42);

        const double bpm = 120;
        double beatDuration = 60.0 / bpm;

        for (int i = 0; i < frameCount; i++)
        {
            double time = (double)i / sampleRate;

            double beatPosition = time % beatDuration;
            double halfBeatPosition = time % (beatDuration / 2);

            int beat = (int)(time / beatDuration) % 4;

            double noise = random.NextDouble() * 2 - 1;

            double kick = 0;
            double snare = 0;

            // Kick drum

            if (beat == 0 || beat == 2)
            {
                double phase = 2 * Math.PI *
                    (55 * beatPosition + 2 * (1 - Math.Exp(-45 * beatPosition)));

                kick = Math.Sin(phase) * Math.Exp(-15 * beatPosition) * 0.78;
            }

            // Snare drum

            if (beat == 1 || beat == 3)
            {
                snare = noise * Math.Exp(-20 * beatPosition) * 0.7;
            }

            // Hi-hat

            double hiHat = noise * Math.Exp(-65 * halfBeatPosition) * 0.2;

            // Variation in playing intensity

            double intensity = 0.7 + 0.3 * Math.Sin(time * 0.8);

            // Stereo channels

            left[i] = (float)((kick + snare * 0.85 + hiHat) * intensity);
            right[i] = (float)((kick * 0.92 + snare + hiHat * 0.65) * intensity);
        }

        return new AudioBuffer(left, right, sampleRate);
    }
}