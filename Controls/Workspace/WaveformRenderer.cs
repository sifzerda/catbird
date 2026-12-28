using Catbird.Models;
using SkiaSharp;

namespace Catbird.Controls.Workspace;

public sealed partial class WaveformRenderer : IDisposable
{
    public const float LabelWidth = 64f;
    public const float TimelineHeight = 36f;

    public double VerticalZoom { get; set; } = WaveformScale.Default;

    // Convert an audio sample into its displayed amplitude

    private float DisplayAmplitude(float sample)
    {
        if (!float.IsFinite(sample))
            return 0;

        return WaveformScale.ScaleAmplitude(sample, VerticalZoom);
    }

    private readonly WaveformCache leftCache = new();
    private readonly WaveformCache rightCache = new();

    private readonly SKPaint gridPaint = new()
    {
        Color = SKColor.Parse("#252B33"),
        StrokeWidth = 1,
        IsAntialias = false
    };

    private readonly SKPaint centrePaint = new()
    {
        Color = SKColor.Parse("#46515E"),
        StrokeWidth = 1,
        IsAntialias = false
    };

    private readonly SKPaint waveformPaint = new()
    {
        Color = SKColor.Parse("#38BDF8"),
        StrokeWidth = 1,
        IsAntialias = false
    };

    private readonly SKPaint sampleLinePaint = new()
    {
        Color = SKColor.Parse("#38BDF8"),
        StrokeWidth = 1.4f,
        IsAntialias = true,
        Style = SKPaintStyle.Stroke
    };

    private readonly SKPaint samplePointPaint = new()
    {
        Color = SKColor.Parse("#7DD3FC"),
        IsAntialias = true,
        Style = SKPaintStyle.Fill
    };

    private readonly SKPaint textPaint = new()
    {
        Color = SKColor.Parse("#A0A8B5"),
        IsAntialias = true
    };

    private readonly SKPaint accentTextPaint = new()
    {
        Color = SKColor.Parse("#38BDF8"),
        IsAntialias = true
    };

    private readonly SKPaint panelPaint = new()
    {
        Color = SKColor.Parse("#1A1D22")
    };

    private readonly SKPaint selectionPaint = new()
    {
        Color = new SKColor(56, 189, 248, 55)
    };

    private readonly SKPaint selectionEdgePaint = new()
    {
        Color = SKColor.Parse("#38BDF8"),
        StrokeWidth = 1
    };

    private readonly SKPaint cursorPaint = new()
    {
        Color = SKColors.White,
        StrokeWidth = 1.5f,
        IsAntialias = true
    };

    private readonly SKFont font = new(SKTypeface.Default, 11);

    private readonly SKFont channelFont = new(SKTypeface.Default, 13);

    // Main rendering method

    public void Render(
        SKCanvas canvas,
        float width,
        float height,
        WaveformData? audio,
        double cursorPosition,
        double selectionStart,
        double selectionEnd,
        double zoomLevel,
        double scrollPosition,
        WaveformViewport? viewport = null)
    {
        canvas.Clear(SKColor.Parse("#101216"));

        if (width <= LabelWidth || height <= TimelineHeight + 40)
            return;

        if (audio == null || audio.TotalFrames == 0 || audio.PeakCount == 0)
        {
            DrawEmptyState(canvas, width, height);

            return;
        }

        float contentWidth = width - LabelWidth;
        float channelHeight = (height - TimelineHeight) / 2;

        int columns = Math.Max(1, (int)contentWidth);

        double duration = audio.DurationSeconds;
        double visibleDuration = duration / Math.Max(1, zoomLevel);
        double visibleStart = Math.Clamp(scrollPosition, 0, Math.Max(0, duration - visibleDuration));
        double visibleEnd = visibleStart + visibleDuration;

        // Determine visible overview peak pairs

        int pairCount = audio.PeakCount / 2;
        double pairsPerSecond = audio.FramesPerPeak > 0
            ? (double)audio.SampleRate / audio.FramesPerPeak
            : pairCount / duration;
        int firstPair = Math.Clamp((int)Math.Floor(visibleStart * pairsPerSecond), 0, pairCount - 1);
        int lastPair = Math.Clamp((int)Math.Ceiling(visibleEnd * pairsPerSecond), firstPair + 1, pairCount);
        int startIndex = firstPair * 2;
        int endIndex = lastPair * 2;

        leftCache.Build(audio.LeftChannel, columns, startIndex, endIndex);
        rightCache.Build(audio.RightChannel, columns, startIndex, endIndex);

        // Timeline
        DrawTimeline(canvas, width, height, visibleStart, visibleDuration);

        // Channel grids
        DrawChannelGrid(canvas, width, TimelineHeight, channelHeight, "L");
        DrawChannelGrid(canvas, width, TimelineHeight + channelHeight, channelHeight, "R");

        // Clip drawing to waveform area

        canvas.Save();
        canvas.ClipRect(new SKRect(LabelWidth, 0, width, height));

        // Cached waveforms
        // Waveforms

        if (viewport != null)
        {
            DrawViewportChannel(
                canvas,
                viewport,
                viewport.LeftChannel,
                contentWidth,
                TimelineHeight,
                channelHeight,
                visibleStart,
                visibleDuration);

            DrawViewportChannel(
                canvas,
                viewport,
                viewport.RightChannel,
                contentWidth,
                TimelineHeight + channelHeight,
                channelHeight,
                visibleStart,
                visibleDuration);
        }
        else
        {
            DrawChannel(canvas, leftCache, TimelineHeight, channelHeight);

            DrawChannel(
                canvas, rightCache,
                TimelineHeight + channelHeight,
                channelHeight);
        }

        // Selection

        if (selectionEnd > visibleStart && selectionStart < visibleEnd)
        {
            double relativeStart = Math.Max(0, selectionStart - visibleStart);
            double relativeEnd = Math.Min(visibleDuration, selectionEnd - visibleStart);

            DrawSelection(canvas, contentWidth, height, visibleDuration, relativeStart, relativeEnd);
        }

        // Playback cursor
        if (cursorPosition >= visibleStart && cursorPosition <= visibleEnd)
        {
            DrawCursor(canvas, contentWidth, height, visibleDuration, cursorPosition - visibleStart);
        }
        canvas.Restore();
    }

    // Empty workspace

    private void DrawEmptyState(SKCanvas canvas, float width, float height)
    {
        canvas.DrawText("No audio loaded", width / 2, height / 2, SKTextAlign.Center, channelFont, textPaint);
    }

    // Timeline and vertical grid

    private void DrawTimeline(SKCanvas canvas, float width, float height, double visibleStart, double visibleDuration)
    {
        float contentWidth = width - LabelWidth;

        canvas.DrawRect(0, 0, width, TimelineHeight, panelPaint);

        double[] intervals =
        {
        0.00001, 0.00002, 0.00005,
        0.0001, 0.0002, 0.0005,
        0.001, 0.002, 0.005,
        0.01, 0.02, 0.05,
        0.1, 0.2, 0.5,
        1, 2, 5, 10, 15, 30,
        60, 120, 300, 600, 900,
        1800, 3600, 7200, 14400
    };

        double majorInterval = intervals[^1];

        foreach (double interval in intervals)
        {
            if (contentWidth * interval / visibleDuration >= 100)
            {
                majorInterval = interval;
                break;
            }
        }

        double minorInterval = majorInterval / 5;
        double visibleEnd = visibleStart + visibleDuration;

        long firstTick = (long)Math.Floor(visibleStart / minorInterval);
        long lastTick = (long)Math.Ceiling(visibleEnd / minorInterval);

        for (long i = firstTick; i <= lastTick; i++)
        {
            double time = i * minorInterval;

            float x = LabelWidth + (float)((time - visibleStart) / visibleDuration * contentWidth);

            if (x < LabelWidth || x > width)
                continue;

            bool major = i % 5 == 0;

            float tickHeight = major ? 12 : 5;

            canvas.DrawLine(x, TimelineHeight - tickHeight, x, TimelineHeight, centrePaint);

            if (!major)
                continue;

            canvas.DrawLine(x, TimelineHeight, x, height, gridPaint);

            if (x + 90 > width)
                continue;

            string label = FormatTime(time, majorInterval);

            canvas.DrawText(label, x + 4, 16, SKTextAlign.Left, font, textPaint);
        }

        canvas.DrawLine(0, TimelineHeight, width, TimelineHeight, centrePaint);
    }

    // Channel background and amplitude scale

    private void DrawChannelGrid(SKCanvas canvas, float width, float top, float height, string channel)
    {
        float centre = top + height / 2;
        float amplitude = height * 0.44f;

        canvas.DrawRect(0, top, LabelWidth, height, panelPaint);
        canvas.DrawLine(LabelWidth, top, LabelWidth, top + height, gridPaint);
        canvas.DrawLine(LabelWidth, centre, width, centre, centrePaint);
        canvas.DrawLine(LabelWidth, centre - amplitude / 2, width, centre - amplitude / 2, gridPaint);
        canvas.DrawLine(LabelWidth, centre + amplitude / 2, width, centre + amplitude / 2, gridPaint);
        canvas.DrawLine(0, top + height, width, top + height, centrePaint);
        canvas.DrawText(channel, 8, centre + 4, SKTextAlign.Left, channelFont, accentTextPaint);

        if (height < 100)
            return;

        double visibleAmplitude = 1.0 / WaveformScale.Clamp(VerticalZoom);

        DrawAmplitudeLabel(canvas, FormatAmplitude(visibleAmplitude), centre - amplitude);
        DrawAmplitudeLabel(canvas, FormatAmplitude(visibleAmplitude / 2), centre - amplitude / 2);
        DrawAmplitudeLabel(canvas, "0", centre);
        DrawAmplitudeLabel(canvas, FormatAmplitude(-visibleAmplitude / 2), centre + amplitude / 2);
        DrawAmplitudeLabel(canvas, FormatAmplitude(-visibleAmplitude), centre + amplitude);
    }

    // Format amplitude labels according to the current zoom

    private static string FormatAmplitude(double value)
    {
        double absolute = Math.Abs(value);

        return absolute switch
        {
            >= 1 => value.ToString("0.##"),
            >= 0.1 => value.ToString("0.###"),
            >= 0.01 => value.ToString("0.####"),
            _ => value.ToString("0.#####")
        };
    }

    private void DrawAmplitudeLabel(SKCanvas canvas, string label, float y)
    {
        canvas.DrawText(label, LabelWidth - 8, y + 4, SKTextAlign.Right, font, textPaint);
    }

    // Waveform

    private void DrawChannel(SKCanvas canvas, WaveformCache cache, float top, float height)
    {
        float centre = top + height / 2;
        float amplitude = height * 0.44f;

        for (int x = 0; x < cache.Count; x++)
        {
            float min = cache.GetMinimum(x);
            float max = cache.GetMaximum(x);

            float y1 = centre - DisplayAmplitude(max) * amplitude;
            float y2 = centre - DisplayAmplitude(min) * amplitude;

            float drawX = LabelWidth + x;

            canvas.DrawLine(drawX, y1, drawX, Math.Max(y1 + 1, y2), waveformPaint);
        }
    }

    // Render a detailed waveform viewport

    private void DrawViewportChannel(
        SKCanvas canvas,
        WaveformViewport viewport,
        float[] samples,
        float width,
        float top,
        float height,
        double visibleStart,
        double visibleDuration)
    {
        if (samples.Length == 0 || visibleDuration <= 0)
            return;

        float centre = top + height / 2;

        float amplitude = height * 0.44f;

        double firstVisibleFrame =
            visibleStart * viewport.SampleRate;

        double visibleFrames =
            visibleDuration * viewport.SampleRate;

        double pixelsPerFrame = width / visibleFrames;

        canvas.Save();

        canvas.ClipRect(new SKRect(
            LabelWidth,
            top,
            LabelWidth + width,
            top + height));

        // Individual sample rendering

        if (viewport.IsRawAudio && pixelsPerFrame >= 0.5)
        {
            DrawIndividualSamples(
                canvas,
                samples,
                viewport.FirstFrame,
                firstVisibleFrame,
                pixelsPerFrame,
                centre,
                amplitude);

            canvas.Restore();

            return;
        }

        // Aggregate visible peaks into screen columns

        int columns = Math.Max(1, (int)width);

        int stride = viewport.IsRawAudio ? 1 : 2;

        int framesPerPeak = viewport.FramesPerPeak;

        int count = samples.Length / stride;

        for (int x = 0; x < columns; x++)
        {
            double frameStart =
                firstVisibleFrame + x / pixelsPerFrame;

            double frameEnd =
                firstVisibleFrame + (x + 1) / pixelsPerFrame;

            int start = (int)Math.Floor(
                (frameStart - viewport.FirstFrame) / framesPerPeak);

            int end = (int)Math.Ceiling(
                (frameEnd - viewport.FirstFrame) / framesPerPeak);

            start = Math.Clamp(start, 0, count);

            end = Math.Clamp(end, 0, count);

            if (end <= start)
                continue;

            float min = float.MaxValue;
            float max = float.MinValue;

            for (int i = start; i < end; i++)
            {
                int index = i * stride;

                float low = samples[index];

                float high = viewport.IsRawAudio
                    ? low
                    : samples[index + 1];

                min = Math.Min(min, low);
                max = Math.Max(max, high);
            }

            float y1 = centre - DisplayAmplitude(max) * amplitude;
            float y2 = centre - DisplayAmplitude(min) * amplitude;

            float drawX = LabelWidth + x;

            canvas.DrawLine(drawX, y1, drawX, Math.Max(y1 + 1, y2), waveformPaint);
        }

        canvas.Restore();
    }

    // Draw original audio samples at high magnification

    private void DrawIndividualSamples(
        SKCanvas canvas,
        float[] samples,
        long firstFrame,
        double firstVisibleFrame,
        double pixelsPerFrame,
        float centre,
        float amplitude)
    {
        float previousX = 0;
        float previousY = 0;

        bool hasPrevious = false;

        for (int i = 0; i < samples.Length; i++)
        {
            double frame = firstFrame + i;

            float x = LabelWidth + (float)((frame - firstVisibleFrame) * pixelsPerFrame);
            float y = centre - DisplayAmplitude(samples[i]) * amplitude;

            if (hasPrevious)
            {
                canvas.DrawLine(previousX, previousY, x, y, sampleLinePaint);
            }

            // Show individual sample points when sufficiently zoomed

            if (pixelsPerFrame >= 5)
            {
                canvas.DrawCircle(x, y, 2.5f, samplePointPaint);
            }

            previousX = x;
            previousY = y;

            hasPrevious = true;
        }
    }

    // Selection highlighting

    private void DrawSelection(SKCanvas canvas, float width, float height, double duration, double start, double end)
    {
        if (end <= start)
            return;

        float x1 = LabelWidth + (float)(start / duration * width);
        float x2 = LabelWidth + (float)(end / duration * width);

        canvas.DrawRect(x1, TimelineHeight, x2 - x1, height - TimelineHeight, selectionPaint);
        canvas.DrawLine(x1, TimelineHeight, x1, height, selectionEdgePaint);
        canvas.DrawLine(x2, TimelineHeight, x2, height, selectionEdgePaint);
    }

    private static SKPath CreateCursorMarker()
    {
        using var builder = new SKPathBuilder();

        builder.MoveTo(-5, -8);
        builder.LineTo(5, -8);
        builder.LineTo(0, 0);
        builder.Close();

        return builder.Detach();
    }

    // Playback cursor

    private void DrawCursor(SKCanvas canvas, float width, float height, double duration, double position)
    {
        float x = LabelWidth + (float)(position / duration * width);

        canvas.DrawLine(x, TimelineHeight, x, height, cursorPaint);
        canvas.Save();
        canvas.Translate(x, TimelineHeight);
        canvas.DrawPath(cursorMarker, cursorPaint);
        canvas.Restore();
    }

    // Timeline formatting

    private static string FormatTime(double seconds, double interval)
    {
        TimeSpan time = TimeSpan.FromSeconds(seconds);

        string hours = ((long)time.TotalHours).ToString("00");

        if (interval < 0.001)
            return $"{hours}:{time:mm\\:ss\\.fffff}";

        if (interval < 1)
            return $"{hours}:{time:mm\\:ss\\.fff}";

        if (seconds >= 3600)
            return $"{hours}:{time:mm\\:ss}";

        return time.ToString(@"mm\:ss");
    }

    // Recalculate waveform after audio changes

    public void InvalidateCache()
    {
        leftCache.Invalidate();
        rightCache.Invalidate();
    }

    private readonly SKPath cursorMarker = CreateCursorMarker();

    // Release native graphics resources

    public void Dispose()
    {
        leftCache.Clear();
        rightCache.Clear();

        gridPaint.Dispose();
        centrePaint.Dispose();
        waveformPaint.Dispose();
        textPaint.Dispose();
        accentTextPaint.Dispose();
        panelPaint.Dispose();
        selectionPaint.Dispose();
        selectionEdgePaint.Dispose();
        cursorPaint.Dispose();
        cursorMarker.Dispose();
        font.Dispose();
        channelFont.Dispose();
        sampleLinePaint.Dispose();
        samplePointPaint.Dispose();
    }
}
