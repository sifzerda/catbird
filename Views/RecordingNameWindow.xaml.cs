using System.Windows;
using System.Windows.Controls;
using Catbird.Services;

namespace Catbird.Views;

public partial class RecordingNameWindow : Window
{
    private readonly string path;
    private readonly Func<string, string> preview;

    public RecordingNameWindow(string path, Func<string, string> preview)
    {
        InitializeComponent();
        this.path = path;
        this.preview = preview;
        PatternInput.Text = RecordingNames.Load(path);
        PatternInput.TextChanged += (_, _) => RefreshPreview();
        Loaded += (_, _) =>
        {
            PatternInput.Focus();
            PatternInput.CaretIndex = PatternInput.Text.Length;
        };
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        try
        {
            PreviewName.Text = preview(PatternInput.Text);
            SaveButton.IsEnabled = true;
        }
        catch (FormatException ex)
        {
            PreviewName.Text = ex.Message;
            SaveButton.IsEnabled = false;
        }
    }

    private void InsertToken(object sender, RoutedEventArgs e)
    {
        string token = (string)((Button)sender).Content;
        int index = PatternInput.SelectionStart;
        if (PatternInput.Text.Length - PatternInput.SelectionLength + token.Length > 120) return;
        PatternInput.SelectedText = token;
        PatternInput.Select(index + token.Length, 0);
        PatternInput.Focus();
    }

    private void Preset(object sender, RoutedEventArgs e)
    {
        PatternInput.Text = (string)((Button)sender).Tag;
        PatternInput.CaretIndex = PatternInput.Text.Length;
        PatternInput.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try { RecordingNames.Save(path, PatternInput.Text); }
        catch (Exception ex) { PreviewName.Text = ex.Message; return; }
        DialogResult = true;
    }
}
