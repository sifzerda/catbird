using System.IO;
using System.Windows;

namespace Catbird.Views;

public partial class RenameSessionWindow : Window
{
    public string RecordingName { get; private set; }

    public RenameSessionWindow(string currentName)
    {
        InitializeComponent();

        RecordingName = currentName;

        NameInput.Text = currentName;

        Loaded += RenameSessionWindow_Loaded;
    }

    private void RenameSessionWindow_Loaded(object sender, RoutedEventArgs e)
    {
        NameInput.Focus();
        NameInput.SelectAll();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        string name = NameInput.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            ShowError("Enter a recording name.");
            return;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            ShowError("The recording name contains invalid characters.");
            return;
        }

        if (name.EndsWith('.'))
        {
            ShowError("The recording name cannot end with a full stop.");
            return;
        }

        RecordingName = name;

        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;

        NameInput.Focus();
    }
}