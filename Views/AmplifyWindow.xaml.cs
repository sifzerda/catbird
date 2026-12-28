using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Editing;

namespace Catbird.Views;

public partial class AmplifyWindow : Window
{
    private bool syncing;
    private readonly CancellationTokenSource cancellation = new();
    public double Peak { get; private set; }
    public double GainDb { get; private set; }
    public bool AllowClipping => ClippingBox.IsChecked == true;

    public AmplifyWindow(TimeSpan duration, bool whole, Func<CancellationToken, Task<AudioLevelAnalysis>> measure)
    {
        InitializeComponent();
        ScopeText.Text = (whole ? "Entire recording" : "Selected audio") + "   /   " + duration.ToString("c");
        GainInput.TextChanged += (_, _) => { if (!syncing) RefreshGain(); };
        GainSlider.ValueChanged += (_, _) =>
        {
            if (!syncing) SetGain(Math.Round(GainSlider.Value, 2));
        };
        ClippingBox.Click += (_, _) => RefreshGain();
        Closed += (_, _) => { cancellation.Cancel(); cancellation.Dispose(); };
        Loaded += async (_, _) =>
        {
            var token = cancellation.Token;
            GainInput.Focus();
            GainInput.SelectAll();
            try
            {
                var result = await measure(token);
                if (token.IsCancellationRequested) return;
                CurrentPeak.Text = result.IsSilent ? "Silent" : $"{result.PeakDb:F2} dBFS";
                Peak = result.Peak;
                if (Peak == 0) { Message("This region is silent. Gain cannot add sound.", true); return; }
                SafeButton.IsEnabled = SafeGain >= -60;
                RefreshGain();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!token.IsCancellationRequested) Message(ex.Message, true); }
        };
    }

    private double SafeGain => Math.Min(60, Math.Floor((GainEdit.CeilingDb - 20 * Math.Log10(Peak)) * 100) / 100);

    private void Message(string text, bool error)
    {
        Feedback.Text = text;
        Feedback.Foreground = (Brush)FindResource(error ? "ErrorBrush" : "TextPrimaryBrush");
    }

    private void SetGain(double value)
    {
        syncing = true;
        GainInput.Text = value.ToString("0.##", CultureInfo.CurrentCulture);
        syncing = false;
        RefreshGain();
    }

    private void RefreshGain()
    {
        ApplyButton.IsEnabled = false;
        OutputPeak.Text = "-";
        if (!double.TryParse(GainInput.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double db)
            || !double.IsFinite(db) || db < -60 || db > 60)
        {
            if (Peak > 0) Message("Enter a gain between -60 and +60 dB.", true);
            return;
        }
        syncing = true;
        GainSlider.Value = db;
        syncing = false;
        if (Peak <= 0) return;
        double predicted = 20 * Math.Log10(Peak) + db;
        OutputPeak.Text = $"{predicted:F2} dBFS";
        try { GainEdit.CheckGain(Peak, db, AllowClipping); }
        catch (InvalidOperationException ex) { Message(ex.Message, true); return; }
        GainDb = db;
        ApplyButton.IsEnabled = db != 0;
        if (predicted >= 0) Message("This gain reaches full scale and may distort playback or export.", true);
        else Message(db == 0 ? "Use positive gain to raise volume or negative gain to lower it."
            : "Both channels receive the same gain. The original recording is preserved.", false);
    }

    private void Safe_Click(object sender, RoutedEventArgs e) => SetGain(SafeGain);

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        RefreshGain();
        if (ApplyButton.IsEnabled) DialogResult = true;
    }
}
