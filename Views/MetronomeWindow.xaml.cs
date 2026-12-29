using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services;
using Catbird.Services.Audio.Devices;
using Catbird.Services.Audio.Playback;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Views;

public partial class MetronomeWindow : Window
{
    public sealed record Options(int Bpm, int SignatureIndex, int Volume, bool AccentFirst, string? DeviceId,
        bool Linked = false, int LeadIndex = 0);
    private static readonly int[] Bars = [0, 1, 2, 4];
    public bool FollowRecord => Follow.IsChecked == true;
    private bool linkedRun;
    private static readonly string[] Signatures = ["2/4", "3/4", "4/4", "5/4", "6/8", "7/8", "9/8", "12/8"];
    private static readonly int[] Counts = [2, 3, 4, 5, 6, 7, 9, 12];
    private readonly string path = Path.Combine(new SettingsService().SettingsDirectory, "metronome.json");
    private MMDeviceEnumerator? enumerator;
    private MMDevice? endpoint;
    private WasapiPlayer? player;
    private MetronomeProvider? source;
    private readonly Stopwatch taps = new();
    private int intervals;
    private double lastTap;

    public MetronomeWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height * .92;
        var settings = new Options(100, 2, 20, true, null);
        try { if (File.Exists(path)) settings = JsonSerializer.Deserialize<Options>(File.ReadAllText(path)) ?? settings; }
        catch (Exception ex) { Debug.WriteLine(ex); }
        Follow.IsChecked = settings.Linked;
        Lead.SelectedIndex = Math.Clamp(settings.LeadIndex, 0, Bars.Length - 1);
        Signature.ItemsSource = Signatures;
        Signature.SelectedIndex = Math.Clamp(settings.SignatureIndex, 0, Counts.Length - 1);
        Tempo.Value = Math.Clamp(settings.Bpm, 30, 300);
        Gain.Value = Math.Clamp(settings.Volume, 0, 100);
        Accent.IsChecked = settings.AccentFirst;
        try
        {
            var outputs = new AudioDeviceService().GetPlaybackDevices(AudioHostType.Wasapi);
            Output.ItemsSource = outputs;
            Output.SelectedItem = settings.DeviceId == null
                ? outputs.FirstOrDefault(o => o.IsDefault) ?? outputs.FirstOrDefault()
                : outputs.FirstOrDefault(o => o.Id == settings.DeviceId);
        }
        catch (Exception ex) { Info.Text = ex.Message; }
        Tempo.ValueChanged += (_, _) => UpdateClick();
        Gain.ValueChanged += (_, _) => UpdateClick();
        Signature.SelectionChanged += (_, _) => UpdateClick();
        Accent.Click += (_, _) => UpdateClick();
        Closed += (_, _) => { linkedRun = false; StopClick(); Save(); };
        if (string.IsNullOrEmpty(Info.Text)) UpdateClick();
    }

    private int Index => Math.Max(0, Signature.SelectedIndex);
    private void UpdateClick()
    {
        source?.Configure((int)Tempo.Value, Counts[Index], (int)Gain.Value, Accent.IsChecked == true);
        Info.Text = Index < 4 ? "One click per quarter note." : "One click per eighth note.";
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var settings = new Options((int)Tempo.Value, Index, (int)Gain.Value, Accent.IsChecked == true,
                (Output.SelectedItem as AudioDeviceInfo)?.Id, FollowRecord, Lead.SelectedIndex);
            File.WriteAllText(path, JsonSerializer.Serialize(settings));
        }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private void Slower(object sender, RoutedEventArgs e) => Tempo.Value = Math.Max(30, Tempo.Value - 1);
    private void Faster(object sender, RoutedEventArgs e) => Tempo.Value = Math.Min(300, Tempo.Value + 1);

    private void Tap(object sender, RoutedEventArgs e)
    {
        double now = taps.Elapsed.TotalSeconds;
        if (!taps.IsRunning || now - lastTap > 2.2)
        {
            taps.Restart();
            lastTap = 0;
            intervals = 0;
            Info.Text = "Tap again on the next beat.";
            return;
        }
        if (now - lastTap < .15) return;
        lastTap = now;
        Tempo.Value = Math.Clamp(Math.Round(60 * ++intervals / now), 30, 300);
        UpdateClick();
    }

    private void ToggleClick(object sender, RoutedEventArgs e)
    {
        if (player != null) { StopClick(); return; }
        if (Output.SelectedItem is not AudioDeviceInfo selected)
        {
            Info.Text = "Select a click output. Reopen this window to refresh devices.";
            return;
        }
        try
        {
            enumerator = new MMDeviceEnumerator();
            endpoint = enumerator.GetDevice(selected.Id);
            source = new MetronomeProvider();
            UpdateClick();
            player = new WasapiPlayerBuilder().WithDevice(endpoint).Build();
            player.PlaybackStopped += Stopped;
            player.Init(source);
            player.Play();
            Output.IsEnabled = false;
            Toggle.Content = "Stop metronome";
            Save();
        }
        catch (Exception ex) { StopClick(); Info.Text = ex.Message; }
    }

    public async Task StartLinkedAsync(CancellationToken token, Action<string> report)
    {
        token.ThrowIfCancellationRequested();
        if (player != null) StopClick();
        int bars = Bars[Math.Max(0, Lead.SelectedIndex)];
        int bpm = (int)Tempo.Value;
        int beats = Counts[Index];
        long target = MetronomeProvider.CountInFrames(bpm, beats, bars);
        ToggleClick(this, new RoutedEventArgs());
        if (player == null || source == null) throw new InvalidOperationException(Info.Text);
        var clock = source;
        var output = player;
        linkedRun = true;
        TimingControls.IsEnabled = LinkControls.IsEnabled = Toggle.IsEnabled = false;
        var watch = Stopwatch.StartNew();
        int previous = -1;
        while (target > 0)
        {
            token.ThrowIfCancellationRequested();
            if (player != output || source != clock) throw new OperationCanceledException();
            long audible = Math.Max(0L, clock.Frames - (long)(output.CurrentLatency.TotalSeconds * 48000));
            if (audible >= target) break;
            if (watch.Elapsed.TotalSeconds > target / 48000.0 + 5)
                throw new TimeoutException("The metronome output stalled during count-in.");
            int elapsed = (int)(audible * bpm / 2880000);
            if (previous != elapsed)
            {
                previous = elapsed;
                Info.Text = $"Count-in   {elapsed + 1} / {bars * beats}   •   Stop to cancel";
                report(Info.Text);
            }
            await Task.Delay(10, token);
        }
        token.ThrowIfCancellationRequested();
        TimingControls.IsEnabled = true;
        Info.Text = "Following recording. Close this window to silence the click.";
    }

    public void PauseLinked(bool paused)
    {
        if (!linkedRun || player == null) return;
        try
        {
            if (paused) player.Pause();
            else player.Play();
            Info.Text = paused ? "Paused with recording." : "Following recording.";
        }
        catch (Exception ex) { EndLinked(); Info.Text = ex.Message; }
    }

    public void EndLinked()
    {
        if (!linkedRun) return;
        linkedRun = false;
        StopClick();
        TimingControls.IsEnabled = LinkControls.IsEnabled = Toggle.IsEnabled = true;
        UpdateClick();
    }

    private void Stopped(object? sender, StoppedEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (player == null || !ReferenceEquals(sender, player)) return;
            if (linkedRun) EndLinked(); else StopClick();
            Info.Text = e.Exception?.Message ?? "Click output stopped.";
        });
    }

    private void StopClick()
    {
        var old = player;
        player = null;
        if (old != null)
        {
            old.PlaybackStopped -= Stopped;
            try { old.Stop(); } catch (Exception ex) { Debug.WriteLine(ex); }
            try { old.Dispose(); } catch (Exception ex) { Debug.WriteLine(ex); }
        }
        endpoint?.Dispose();
        endpoint = null;
        enumerator?.Dispose();
        enumerator = null;
        source = null;
        Output.IsEnabled = true;
        Toggle.Content = "Start metronome";
    }
}
