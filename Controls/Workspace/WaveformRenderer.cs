using Catbird.Models;
using SkiaSharp;

namespace Catbird.Controls.Workspace;

public sealed class WaveformRenderer : IDisposable
{
    public const float LabelWidth = 64f;
    public const float TimelineHeight = 36f;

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
        double selectionEnd)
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

        // Build or reuse cached peaks

        leftCache.Build(audio.LeftChannel, columns, 0, audio.PeakCount);
        rightCache.Build(audio.RightChannel, columns, 0, audio.PeakCount);

        // Timeline
        DrawTimeline(canvas, width, height, audio.DurationSeconds);

        // Channel grids
        DrawChannelGrid(canvas, width, TimelineHeight, channelHeight, "L");
        DrawChannelGrid(canvas, width, TimelineHeight + channelHeight, channelHeight, "R");

        // Cached waveforms
        DrawChannel(canvas, leftCache, TimelineHeight, channelHeight);
        DrawChannel(canvas, rightCache, TimelineHeight + channelHeight, channelHeight);

        // Selection overlay
        DrawSelection(canvas, contentWidth, height, audio.DurationSeconds, selectionStart, selectionEnd);

        // Playback cursor
        DrawCursor(canvas, contentWidth, height, audio.DurationSeconds, cursorPosition);
    }

    // Empty workspace

    private void DrawEmptyState(SKCanvas canvas, float width, float height)
    {
        canvas.DrawText(
            "No audio loaded",
            width / 2,
            height / 2,
            SKTextAlign.Center,
            channelFont,
            textPaint);
    }

    // Timeline and vertical grid

    private void DrawTimeline(SKCanvas canvas, float width, float height, double duration)
    {
        float contentWidth = width - LabelWidth;

        canvas.DrawRect(0, 0, width, TimelineHeight, panelPaint);

        double[] intervals =
        {
            0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 5,
            10, 15, 30, 60, 120, 300, 600, 1800, 3600
        };

        double majorInterval = intervals[^1];

        foreach (double interval in intervals)
        {
            if (contentWidth * interval / duration >= 65)
            {
                majorInterval = interval;
                break;
            }
        }

        double minorInterval = majorInterval / 5;

        int tickCount = (int)Math.Floor(duration / minorInterval);

        for (int i = 0; i <= tickCount; i++)
        {
            double time = i * minorInterval;

            float x = LabelWidth + (float)(time / duration * contentWidth);

            bool major = i % 5 == 0;

            float tickHeight = major ? 12 : 5;

            canvas.DrawLine(
                x, TimelineHeight - tickHeight,
                x, TimelineHeight, centrePaint);

            if (!major)
                continue;

            canvas.DrawLine(x, TimelineHeight, x, height, gridPaint);

            if (x + 48 > width)
                continue;

            string label = FormatTime(time, majorInterval);

            canvas.DrawText(
                label, x + 4, 16,
                SKTextAlign.Left, font, textPaint);
        }

        canvas.DrawLine(
            0, TimelineHeight, width, TimelineHeight, centrePaint);
    }

    // Channel background and amplitude scale

    private void DrawChannelGrid(
        SKCanvas canvas,
        float width,
        float top,
        float height,
        string channel)
    {
        float centre = top + height / 2;
        float amplitude = height * 0.44f;

        canvas.DrawRect(0, top, LabelWidth, height, panelPaint);

        canvas.DrawLine(LabelWidth, top, LabelWidth, top + height, gridPaint);

        canvas.DrawLine(LabelWidth, centre, width, centre, centrePaint);

        canvas.DrawLine(
            LabelWidth, centre - amplitude / 2,
            width, centre - amplitude / 2, gridPaint);

        canvas.DrawLine(
            LabelWidth, centre + amplitude / 2,
            width, centre + amplitude / 2, gridPaint);

        canvas.DrawLine(0, top + height, width, top + height, centrePaint);

        canvas.DrawText(
            channel, 8, centre + 4,
            SKTextAlign.Left, channelFont, accentTextPaint);

        if (height < 100)
            return;

        DrawAmplitudeLabel(canvas, "1.0", centre - amplitude);
        DrawAmplitudeLabel(canvas, "0.5", centre - amplitude / 2);
        DrawAmplitudeLabel(canvas, "0.0", centre);
        DrawAmplitudeLabel(canvas, "-0.5", centre + amplitude / 2);
        DrawAmplitudeLabel(canvas, "-1.0", centre + amplitude);
    }

    private void DrawAmplitudeLabel(SKCanvas canvas, string label, float y)
    {
        canvas.DrawText(
            label, LabelWidth - 8, y + 4,
            SKTextAlign.Right, font, textPaint);
    }

    // Waveform

    private void DrawChannel(
        SKCanvas canvas,
        WaveformCache cache,
        float top,
        float height)
    {
        float centre = top + height / 2;
        float amplitude = height * 0.44f;

        for (int x = 0; x < cache.Count; x++)
        {
            float min = cache.GetMinimum(x);
            float max = cache.GetMaximum(x);

            float y1 = centre - Math.Clamp(max, -1f, 1f) * amplitude;
            float y2 = centre - Math.Clamp(min, -1f, 1f) * amplitude;

            float drawX = LabelWidth + x;

            canvas.DrawLine(
                drawX, y1,
                drawX, Math.Max(y1 + 1, y2),
                waveformPaint);
        }
    }

    // Selection highlighting

    private void DrawSelection(
        SKCanvas canvas,
        float width,
        float height,
        double duration,
        double start,
        double end)
    {
        if (end <= start)
            return;

        float x1 = LabelWidth + (float)(start / duration * width);
        float x2 = LabelWidth + (float)(end / duration * width);

        canvas.DrawRect(
            x1, TimelineHeight, x2 - x1,
            height - TimelineHeight, selectionPaint);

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

    private void DrawCursor(
        SKCanvas canvas,
        float width,
        float height,
        double duration,
        double position)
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

        if (interval < 1)
            return time.ToString(@"mm\:ss\.ff");

        if (seconds >= 3600)
            return time.ToString(@"hh\:mm\:ss");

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
    }
}