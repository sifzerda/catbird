using Catbird.Models;

namespace Catbird.Controls.Workspace;

// One instance per channel. The workspace publishes new arrays after edits.
public sealed class ViewportColumns
{
    private WeakReference<float[]>? source;
    private (int Width, long First, int Step, double Start, double Scale) key;
    private (float Low, float High, bool Present)[] peaks = [];

    public void Invalidate() => source = null;

    public void Clear()
    {
        Invalidate();
        peaks = [];
    }

    public bool Update(WaveformViewport viewport, float[] samples, int width,
        double firstVisibleFrame, double pixelsPerFrame)
    {
        var next = (width, viewport.FirstFrame, viewport.FramesPerPeak, firstVisibleFrame, pixelsPerFrame);
        if (key == next && source != null && source.TryGetTarget(out var previous) &&
            ReferenceEquals(previous, samples)) return false;

        if (peaks.Length < width) peaks = new (float, float, bool)[width];
        int stride = viewport.IsRawAudio ? 1 : 2;
        int count = samples.Length / stride;
        int step = viewport.FramesPerPeak;
        double from = (firstVisibleFrame - viewport.FirstFrame) / step;
        for (int x = 0; x < width; x++)
        {
            double to = (firstVisibleFrame + (x + 1) / pixelsPerFrame - viewport.FirstFrame) / step;
            int start = (int)Math.Clamp(Math.Floor(from), 0d, count);
            int end = (int)Math.Clamp(Math.Ceiling(to), 0d, count);
            from = to;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = start * stride; i < end * stride; i += stride)
            {
                low = Math.Min(low, samples[i]);
                high = Math.Max(high, samples[i + stride - 1]);
            }
            peaks[x] = (low, high, end > start);
        }

        key = next;
        if (source == null) source = new WeakReference<float[]>(samples);
        else source.SetTarget(samples);
        return true;
    }

    public (float Low, float High, bool Present) this[int column] =>
        (uint)column < (uint)key.Width && source != null ? peaks[column] : throw new ArgumentOutOfRangeException(nameof(column));
}
