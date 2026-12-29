using System.Windows;
using Catbird.Models;

namespace Catbird.Views;

public partial class UnsavedRecordingWindow : Window
{
    public UnsavedRecordingAction SelectedAction { get; private set; }
        = UnsavedRecordingAction.Cancel;

    public UnsavedRecordingWindow(RecordingSession session)
    {
        InitializeComponent();

        DataContext = session;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = UnsavedRecordingAction.Save;

        DialogResult = true;
    }

    private void Keep_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = UnsavedRecordingAction.Keep;

        DialogResult = true;
    }

    private void Discard_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = UnsavedRecordingAction.Discard;

        DialogResult = true;
    }
}