using Catbird.Services.Audio;
using SkiaSharp;

namespace Catbird.Controls.Workspace;

public sealed partial class WaveformRenderer
{
    private readonly LivePeak[] livePeaks =
        new LivePeak[LiveWaveformBuffer.Capacity];

    private int livePeakCount;

    private double liveDuration;

    private LiveWaveformBuffer? currentLiveBuffer;

    // Render the active recording

    public void RenderLive(
        SKCanvas canvas,
        float width,
        float height,
        LiveWaveformBuffer buffer,
        bool isPaused)
    {
        canvas.Clear(SKColor.Parse("#101216"));

        if (width <= LabelWidth || height <= TimelineHeight + 40)
            return;

        // Clear previous recording preview

        if (!ReferenceEquals(currentLiveBuffer, buffer))
        {
            currentLiveBuffer = buffer;

            livePeakCount = 0;

            liveDuration = 0;
        }

        // Freeze the preview while paused

        if (!isPaused)
        {
            livePeakCount = buffer.CopyTo(
                livePeaks, out liveDuration);
        }

        float contentWidth = width - LabelWidth;

        float channelHeight = (height - TimelineHeight) / 2;

        double visibleDuration = LiveWaveformBuffer.VisibleSeconds;

        double visibleStart = Math.Max(
            0, liveDuration - visibleDuration);

        // Timeline and channel backgrounds

        DrawTimeline(
            canvas,
            width,
            height,
            visibleStart,
            visibleDuration);

        DrawChannelGrid(
            canvas,
            width,
            TimelineHeight,
            channelHeight,
            "L");

        DrawChannelGrid(
            canvas,
            width,
            TimelineHeight + channelHeight,
            channelHeight,
            "R");

        canvas.Save();

        canvas.ClipRect(
            new SKRect(LabelWidth, 0, width, height));

        // Draw left and right waveforms

        if (livePeakCount > 0)
        {
            DrawLiveChannel(
                canvas,
                contentWidth,
                TimelineHeight,
                channelHeight,
                true);

            DrawLiveChannel(
                canvas,
                contentWidth,
                TimelineHeight + channelHeight,
                channelHeight,
                false);
        }

        // Keep the recording cursor visible

        double cursorPosition = Math.Min(
            visibleDuration,
            liveDuration - visibleStart);

        DrawCursor(
            canvas,
            contentWidth - 1,
            height,
            visibleDuration,
            cursorPosition);

        canvas.Restore();
    }

    // Draw live waveform peak columns

    private void DrawLiveChannel(
        SKCanvas canvas,
        float width,
        float top,
        float height,
        bool leftChannel)
    {
        float centre = top + height / 2;

        float amplitude = height * 0.44f;

        int columns = Math.Max(1, (int)width);

        double peaksPerPixel =
            (double)LiveWaveformBuffer.Capacity / columns;

        int visibleColumns = Math.Min(
            columns,
            (int)Math.Ceiling(livePeakCount / peaksPerPixel));

        for (int x = 0; x < visibleColumns; x++)
        {
            int start = (int)(x * peaksPerPixel);

            int end = Math.Min(
                livePeakCount,
                (int)Math.Ceiling((x + 1) * peaksPerPixel));

            if (start >= livePeakCount)
                break;

            float minimum = float.PositiveInfinity;

            float maximum = float.NegativeInfinity;

            for (int i = start; i < end; i++)
            {
                LivePeak peak = livePeaks[i];

                float min = leftChannel
                    ? peak.LeftMinimum
                    : peak.RightMinimum;

                float max = leftChannel
                    ? peak.LeftMaximum
                    : peak.RightMaximum;

                minimum = Math.Min(minimum, min);

                maximum = Math.Max(maximum, max);
            }

            if (!float.IsFinite(minimum) ||
                !float.IsFinite(maximum))
            {
                continue;
            }

            float y1 = centre -
                DisplayAmplitude(maximum) * amplitude;

            float y2 = centre -
                DisplayAmplitude(minimum) * amplitude;

            float drawX = LabelWidth + x;

            canvas.DrawLine(
                drawX,
                y1,
                drawX,
                Math.Max(y1 + 1, y2),
                waveformPaint);
        }
    }

    // Release the reference to the completed recording

    public void ClearLivePreview()
    {
        currentLiveBuffer = null;

        livePeakCount = 0;

        liveDuration = 0;
    }
}