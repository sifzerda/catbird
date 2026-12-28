using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Catbird.Models;
using Catbird.Services.Audio;
using Catbird.ViewModels;

namespace Catbird.Controls.Panels;

public partial class AudioStatusBar : UserControl
{
    private readonly DispatcherTimer capacityTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromSeconds(5)
    };
    private bool checking;

    public AudioStatusBar()
    {
        InitializeComponent();
        capacityTimer.Tick += RefreshCapacity;
        Loaded += (_, _) =>
        {
            capacityTimer.Start();
            RefreshCapacity(this, EventArgs.Empty);
        };
        Unloaded += (_, _) => capacityTimer.Stop();
    }

    private async void RefreshCapacity(object? sender, EventArgs args)
    {
        if (checking || !IsLoaded || DataContext is not MainViewModel vm) return;
        checking = true;
        try
        {
            var folder = vm.SessionStorageDirectory;
            var root = Path.GetPathRoot(folder) ?? throw new IOException("Recording drive unavailable.");
            long free = await Task.Run(() => new DriveInfo(root).AvailableFreeSpace);
            if (!IsLoaded || DataContext != vm) return;
            CapacityLabel.ClearValue(TextBlock.ForegroundProperty);
            string space = free < RecordingCapacity.Reserve
                ? $"{free / 1048576.0:N0} MiB free" : $"{free / 1073741824.0:N2} GiB free";
            var active = vm.IsRecording ? vm.ActiveSession : null;
            int rate = active?.SampleRate ?? vm.SelectedRecordingFormat?.SampleRate ?? 0;
            int channels = active?.Channels ?? vm.SelectedRecordingFormat?.Channels ?? 0;
            if (rate <= 0 || channels is not (1 or 2))
            {
                CapacityLabel.Text = space + "  •  Time unavailable";
                CapacityLabel.ToolTip = "Select a supported mono or stereo input to estimate recording time.";
                return;
            }
            var format = new AudioFormat(rate, channels);
            var left = RecordingCapacity.Remaining(free, format);
            int warning = RecordingCapacity.WarningMinutes(left);
            string prefix = warning switch { 5 => "Critical · ", 15 => "Low · ", _ => "" };
            if (warning != 0)
                CapacityLabel.SetResourceReference(TextBlock.ForegroundProperty,
                    warning == 5 ? "RecordingBrush" : "WarningBrush");
            CapacityLabel.Text = $"{prefix}{space}  •  ~{RecordingCapacity.Clock(left)} left";
            CapacityLabel.ToolTip = $"{folder}\n{rate:N0} Hz, {channels} ch, 32-bit float\n" +
                "Estimated recording time after reserving 1 GiB. Other disk activity can reduce it.\n" +
                "Low at 15 minutes, critical at 5 minutes. Recording requests a stop at 15 seconds.";
        }
        catch (Exception ex)
        {
            CapacityLabel.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            CapacityLabel.Text = "Storage unavailable";
            CapacityLabel.ToolTip = ex.Message;
        }
        finally { checking = false; }
    }
}
