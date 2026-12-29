using System.Diagnostics;
using System.IO;
using System.Windows;
using Catbird.Models.Audio;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.ViewModels;
using Microsoft.Win32;

namespace Catbird.Views;

public partial class PreferencesWindow : Window
{
    private readonly MainViewModel model;
    private readonly Func<string, string> preview;
    private readonly ExportPreferences exports;
    private static readonly int[] Bits = [16, 24, 32];

    public PreferencesWindow(MainViewModel model, Func<string, string> preview)
    {
        InitializeComponent();
        this.model = model;
        this.preview = preview;
        var directory = new SettingsService().SettingsDirectory;
        exports = ExportPreferences.Load(Path.Combine(directory, "export.json"));
        HostChoice.ItemsSource = model.AudioHosts;
        HostChoice.SelectedItem = model.SelectedAudioHost;
        Level.Value = model.Volume * 100;
        LoopChoice.IsChecked = model.IsLoopEnabled;
        Storage.Text = model.SessionStorageDirectory;
        TemplateBox.TextChanged += (_, _) => RefreshExample();
        TemplateBox.Text = RecordingNames.Load(Path.Combine(directory, "recording-name.txt"));
        FileChoice.ItemsSource = new[] { "WAV", "MP3", "FLAC", "AAC", "M4A", "WMA" };
        WavChoice.ItemsSource = new[] { "16-bit PCM", "24-bit PCM", "32-bit float" };
        FlacChoice.ItemsSource = new[] { "16-bit PCM", "24-bit PCM" };
        CompressionChoice.ItemsSource = new[] { "0   Fast", "5   Balanced", "8   Higher compression" };
        ShowExport(exports);
        RefreshExample();
    }

    private void ShowExport(ExportPreferences p)
    {
        FileChoice.SelectedIndex = p.Format;
        WavChoice.SelectedIndex = Array.IndexOf(Bits, p.WavBits);
        FlacChoice.SelectedIndex = Array.IndexOf(Bits, p.FlacBits);
        CompressionChoice.SelectedIndex = p.CompressionIndex;
        FolderBox.Text = p.Folder;
    }

    private void RefreshExample()
    {
        try { Example.Text = preview(TemplateBox.Text); }
        catch (FormatException ex) { Example.Text = ex.Message; }
    }

    private string? pendingFolder;

    private void ChooseStorage(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose a parent folder for Catbird Sessions" };
        if (picker.ShowDialog(this) != true) return;
        pendingFolder = RecordingFolders.FromParent(picker.FolderName);
        Storage.Text = pendingFolder;
    }

    private void DefaultStorage(object sender, RoutedEventArgs e)
    {
        pendingFolder = model.DefaultRecordingFolder;
        Storage.Text = pendingFolder;
    }

    private void OpenStorage(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(model.SessionStorageDirectory) { UseShellExecute = true }); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose export folder" };
        if (Directory.Exists(FolderBox.Text)) dialog.InitialDirectory = FolderBox.Text;
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }

    private void Defaults(object sender, RoutedEventArgs e)
    {
        HostChoice.SelectedItem = model.AudioHosts.FirstOrDefault(h => h.Type == AudioHostType.Wasapi);
        Level.Value = 100;
        LoopChoice.IsChecked = false;
        TemplateBox.Text = RecordingNames.Default;
        ShowExport(new ExportPreferences());
        DefaultStorage(sender, e);
        Notice.Text = "Defaults selected for all three sections, including 100% volume. Save to apply.";
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (HostChoice.SelectedItem is not AudioHostInfo host)
            {
                AudioTab.IsChecked = true;
                Notice.Text = "Select an audio host.";
                return;
            }
            string pattern = TemplateBox.Text.Trim();
            try { preview(pattern); }
            catch (FormatException) { RecordingTab.IsChecked = true; throw; }
            string folder = FolderBox.Text.Trim();
            if (folder.Length > 0 && (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)))
            {
                ExportTab.IsChecked = true;
                Notice.Text = "Choose an existing export folder or clear the field.";
                return;
            }
            exports.Format = FileChoice.SelectedIndex;
            exports.WavBits = Bits[WavChoice.SelectedIndex];
            exports.FlacBits = Bits[FlacChoice.SelectedIndex];
            exports.CompressionIndex = CompressionChoice.SelectedIndex;
            exports.Folder = folder;
            model.SaveWithRecordingFolder(pendingFolder, () =>
                model.CommitPreferences(host, Level.Value / 100, LoopChoice.IsChecked == true, pattern, exports));
            DialogResult = true;
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
