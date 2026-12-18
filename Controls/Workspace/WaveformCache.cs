namespace Catbird.Controls.Workspace;

public sealed class WaveformCache
{
    private float[] minimums = Array.Empty<float>();
    private float[] maximums = Array.Empty<float>();

    private float[]? cachedSamples;

    private int cachedWidth;
    private int cachedStart;
    private int cachedEnd;

    public int Count => minimums.Length;

    public float GetMinimum(int index) => minimums[index];

    public float GetMaximum(int index) => maximums[index];

    // Build waveform peaks

    public void Build(float[] samples, int width, int startFrame, int endFrame)
    {
        startFrame = Math.Clamp(startFrame, 0, samples.Length);
        endFrame = Math.Clamp(endFrame, startFrame, samples.Length);

        if (width <= 0 || endFrame <= startFrame)
        {
            Invalidate();
            return;
        }

        // Reuse existing cache when nothing has changed

        if (ReferenceEquals(samples, cachedSamples) &&
            cachedWidth == width &&
            cachedStart == startFrame &&
            cachedEnd == endFrame)
        {
            return;
        }

        // Allocate only when the display width changes

        if (minimums.Length != width)
        {
            minimums = new float[width];
            maximums = new float[width];
        }

        int visibleFrames = endFrame - startFrame;

        double framesPerPixel = (double)visibleFrames / width;

        for (int x = 0; x < width; x++)
        {
            int start = startFrame + (int)(x * framesPerPixel);

            int end = x == width - 1
                ? endFrame
                : startFrame + (int)((x + 1) * framesPerPixel);

            start = Math.Min(start, endFrame - 1);
            end = Math.Clamp(end, start + 1, endFrame);

            float min = samples[start];
            float max = samples[start];

            for (int i = start + 1; i < end; i++)
            {
                float sample = samples[i];

                if (sample < min)
                    min = sample;

                if (sample > max)
                    max = sample;
            }

            minimums[x] = min;
            maximums[x] = max;
        }

        cachedSamples = samples;
        cachedWidth = width;
        cachedStart = startFrame;
        cachedEnd = endFrame;
    }

    // Invalidate after editing audio

    public void Invalidate()
    {
        cachedSamples = null;

        cachedWidth = 0;
        cachedStart = 0;
        cachedEnd = 0;
    }

    // Release cached arrays

    public void Clear()
    {
        Invalidate();

        minimums = Array.Empty<float>();
        maximums = Array.Empty<float>();
    }
}