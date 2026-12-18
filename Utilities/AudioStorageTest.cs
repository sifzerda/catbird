using System.IO;
using Catbird.Models;
using Catbird.Utilities;
using Catbird.Services.Audio;

namespace Catbird.Utilities;

public static class AudioStorageTest
{
    public static string Run()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "CatbirdStorageTest",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);

        string path = Path.Combine(directory, "test.pcm");

        try
        {
            var format = new AudioFormat(48000, 2);

            const int durationSeconds = 10;
            const int chunkFrames = 4096;

            long totalFrames = (long)format.SampleRate * durationSeconds;

            float[] buffer = new float[chunkFrames * format.Channels];

            // Write test audio

            using (var writer = new AudioFileWriter(path, format))
            {
                long position = 0;

                while (position < totalFrames)
                {
                    int frames = (int)Math.Min(chunkFrames, totalFrames - position);

                    for (int i = 0; i < frames; i++)
                    {
                        long frame = position + i;

                        float sample = GenerateSample(frame, format.SampleRate);

                        buffer[i * 2] = sample;
                        buffer[i * 2 + 1] = -sample;
                    }

                    writer.Write(buffer.AsSpan(0, frames * 2));

                    position += frames;
                }

                writer.Flush(true);

                Assert(writer.FramesWritten == totalFrames, "Incorrect frame count.");

                Assert(writer.BytesWritten == 3840000, "Incorrect byte count.");

                Assert(writer.Duration == TimeSpan.FromSeconds(10), "Incorrect duration.");
            }

            // Read audio

            using (var reader = new AudioFileReader(path, format))
            {
                Assert(reader.FrameCount == totalFrames, "Reader frame count failed.");

                Assert(reader.FileSize == 3840000, "Reader file size failed.");

                Assert(reader.IncompleteBytes == 0, "Unexpected partial audio frame.");

                // Verify seeking

                long startFrame = 240123;

                int framesRead = reader.ReadFrames(startFrame, buffer);

                Assert(framesRead == chunkFrames, "Audio seek failed.");

                // Verify samples

                for (int i = 0; i < framesRead; i++)
                {
                    float expected = GenerateSample(startFrame + i, format.SampleRate);

                    Assert(buffer[i * 2] == expected, "Left channel mismatch.");

                    Assert(buffer[i * 2 + 1] == -expected, "Right channel mismatch.");
                }

                // Verify end of file

                int remaining = reader.ReadFrames(totalFrames - 10, buffer);

                Assert(remaining == 10, "End-of-file read failed.");

                int beyondEnd = reader.ReadFrames(totalFrames, buffer);

                Assert(beyondEnd == 0, "Reading beyond file failed.");
            }

            // Verify large recording calculations

            long twoHours = format.GetRequiredStorage(TimeSpan.FromHours(2));

            long fourHours = format.GetRequiredStorage(TimeSpan.FromHours(4));

            Assert(twoHours == 2764800000L, "Two-hour storage calculation failed.");

            Assert(fourHours == 5529600000L, "Four-hour storage calculation failed.");

            // Verify incomplete frame detection

            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write))
            {
                stream.WriteByte(123);
            }

            using (var reader = new AudioFileReader(path, format))
            {
                Assert(reader.IncompleteBytes == 1, "Partial frame detection failed.");

                Assert(reader.FrameCount == totalFrames, "Partial frame count failed.");
            }

            return """
                All audio storage tests passed.

                Sample rate: 48,000 Hz
                Channels: Stereo
                Test duration: 10 seconds
                Frames written: 480,000
                File size: 3.84 MB

                Incremental writing: Passed
                Audio reading: Passed
                Sample accuracy: Passed
                Channel separation: Passed
                Random access: Passed
                End-of-file handling: Passed
                Large file calculations: Passed
                Partial frame detection: Passed
                """;
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    private static float GenerateSample(long frame, int sampleRate)
    {
        double time = (double)frame / sampleRate;

        return (float)(Math.Sin(2 * Math.PI * 440 * time) * 0.5);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}