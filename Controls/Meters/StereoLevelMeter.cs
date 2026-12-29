using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Catbird.Controls.Meters;

public sealed class StereoLevelMeter : FrameworkElement
{
    private static readonly Brush BackgroundMeter =
        CreateBrush("#101216");

    private static readonly Brush Green =
        CreateBrush("#38D17A");

    private static readonly Brush Yellow =
        CreateBrush("#F5C451");

    private static readonly Brush Red =
        CreateBrush("#F05252");

    private static readonly Brush ClipOff =
        CreateBrush("#34373E");

    private static readonly Brush PeakBrush =
        CreateBrush("#FFFFFF");

    private static readonly Brush LabelBrush =
        CreateBrush("#A0A7B4");

    private static readonly Typeface LabelTypeface =
        new("Segoe UI");

    private static readonly int[] Scale =
        [-60, -48, -36, -24, -18, -12, -6, 0];

    // Dependency properties

    public static readonly DependencyProperty LeftLevelProperty =
        RegisterLevel(nameof(LeftLevel));

    public static readonly DependencyProperty RightLevelProperty =
        RegisterLevel(nameof(RightLevel));

    public static readonly DependencyProperty LeftPeakProperty =
        RegisterLevel(nameof(LeftPeak));

    public static readonly DependencyProperty RightPeakProperty =
        RegisterLevel(nameof(RightPeak));

    public static readonly DependencyProperty LeftClippingProperty =
        RegisterClip(nameof(LeftClipping));

    public static readonly DependencyProperty RightClippingProperty =
        RegisterClip(nameof(RightClipping));

    public double LeftLevel
    {
        get => (double)GetValue(LeftLevelProperty);
        set => SetValue(LeftLevelProperty, value);
    }

    public double RightLevel
    {
        get => (double)GetValue(RightLevelProperty);
        set => SetValue(RightLevelProperty, value);
    }

    public double LeftPeak
    {
        get => (double)GetValue(LeftPeakProperty);
        set => SetValue(LeftPeakProperty, value);
    }

    public double RightPeak
    {
        get => (double)GetValue(RightPeakProperty);
        set => SetValue(RightPeakProperty, value);
    }

    public bool LeftClipping
    {
        get => (bool)GetValue(LeftClippingProperty);
        set => SetValue(LeftClippingProperty, value);
    }

    public bool RightClipping
    {
        get => (bool)GetValue(RightClippingProperty);
        set => SetValue(RightClippingProperty, value);
    }

    // Draw stereo meters

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        if (ActualWidth < 100 || ActualHeight < 32)
            return;

        double start = 18;
        double width = ActualWidth - 36;

        DrawChannel(dc, "L", start, 2, width,
            LeftLevel, LeftPeak, LeftClipping);

        DrawChannel(dc, "R", start, 16, width,
            RightLevel, RightPeak, RightClipping);

        DrawScale(dc, start, width);
    }

    // Draw individual channel

    private void DrawChannel(
        DrawingContext dc,
        string label,
        double x,
        double y,
        double width,
        double level,
        double peak,
        bool clipping)
    {
        const double height = 10;

        DrawText(dc, label, 0, y - 2, 10);

        dc.DrawRoundedRectangle(
            BackgroundMeter,
            null,
            new Rect(x, y, width, height),
            2, 2);

        DrawRange(dc, x, y, width, height, level, -60, -12, Green);

        DrawRange(dc, x, y, width, height, level, -12, -3, Yellow);

        DrawRange(dc, x, y, width, height, level, -3, 0, Red);

        // Peak hold marker

        if (peak > -60)
        {
            double peakX = x + Normalise(peak) * (width - 2);

            dc.DrawRectangle(
                PeakBrush,
                null,
                new Rect(peakX, y, 2, height));
        }

        // Clipping indicator

        dc.DrawRoundedRectangle(
            clipping ? Red : ClipOff,
            null,
            new Rect(x + width + 5, y, 8, height),
            2, 2);
    }

    // Draw fixed decibel colour ranges

    private static void DrawRange(
        DrawingContext dc,
        double x,
        double y,
        double width,
        double height,
        double level,
        double minimum,
        double maximum,
        Brush brush)
    {
        if (level <= minimum)
            return;

        double start = Normalise(minimum) * width;

        double end = Normalise(Math.Min(level, maximum)) * width;

        if (end <= start)
            return;

        dc.DrawRectangle(
            brush,
            null,
            new Rect(x + start, y, end - start, height));
    }

    // Draw decibel scale

    private void DrawScale(DrawingContext dc, double x, double width)
    {
        foreach (int db in Scale)
        {
            if (width < 240 && db is -48 or -18 or -6)
                continue;

            double position = x + Normalise(db) * width;

            DrawText(
                dc,
                db.ToString(CultureInfo.InvariantCulture),
                position,
                28,
                9,
                true);
        }
    }

    // Draw labels

    private void DrawText(
        DrawingContext dc,
        string text,
        double x,
        double y,
        double size,
        bool centre = false)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            LabelTypeface,
            size,
            LabelBrush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        if (centre)
            x -= formatted.Width / 2;

        dc.DrawText(formatted, new Point(x, y));
    }

    private static double Normalise(double db)
    {
        return Math.Clamp((db + 60) / 60, 0, 1);
    }

    private static DependencyProperty RegisterLevel(string name)
    {
        return DependencyProperty.Register(
            name,
            typeof(double),
            typeof(StereoLevelMeter),
            new FrameworkPropertyMetadata(-60.0, FrameworkPropertyMetadataOptions.AffectsRender));
    }

    private static DependencyProperty RegisterClip(string name)
    {
        return DependencyProperty.Register(
            name,
            typeof(bool),
            typeof(StereoLevelMeter),
            new FrameworkPropertyMetadata(false,
                FrameworkPropertyMetadataOptions.AffectsRender));
    }

    private static Brush CreateBrush(string colour)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));

        brush.Freeze();

        return brush;
    }
}