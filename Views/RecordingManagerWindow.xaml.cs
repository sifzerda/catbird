using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Catbird.ViewModels;

namespace Catbird.Views;

public partial class RecordingManagerWindow : Window
{
    private readonly MainViewModel mainViewModel;
    private readonly RecordingManagerViewModel managerViewModel;

    public RecordingManagerWindow(MainViewModel mainViewModel)
    {
        InitializeComponent();

        this.mainViewModel = mainViewModel;

        var recordings = mainViewModel.Sessions
            .Concat(mainViewModel.ClosedSessions);

        managerViewModel = new RecordingManagerViewModel(
            recordings,
            mainViewModel.SessionStorageDirectory);

        DataContext = managerViewModel;

        managerViewModel.SelectedRecording = mainViewModel.ActiveSession;

        Loaded += RecordingManagerWindow_Loaded;
        Closed += (_, _) => managerViewModel.CancelScan();
    }

    // Focus search when opening

    private async void RecordingManagerWindow_Loaded(
        object sender, RoutedEventArgs e)
    {
        SearchInput.Focus();
        await managerViewModel.RefreshStorageAsync();
    }

    // Open selected recording

    private void OpenRecording_Click(object sender, RoutedEventArgs e)
    {
        OpenSelectedRecording();
    }

    private void OpenSelectedRecording()
    {
        var session = managerViewModel.SelectedRecording;

        if (session == null)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                "Select a recording first.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        if (mainViewModel.OpenManagedRecording(session))
            DialogResult = true;
    }

    // Double-click recording

    private void RecordingsGrid_MouseDoubleClick(
        object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        var row = ItemsControl.ContainerFromElement(
            RecordingsGrid, source) as DataGridRow;

        if (row == null)
            return;

        OpenSelectedRecording();
    }

    // Rename selected recording

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var session = managerViewModel.SelectedRecording;

        if (session == null)
            return;

        mainViewModel.RenameSessionCommand.Execute(session);

        managerViewModel.Refresh();
    }

    // Open session storage directory

    private void OpenStorage_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = mainViewModel.SessionStorageDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                ex.Message,
                "Unable to Open Storage",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // Discard selected recording

    private async void Discard_Click(object sender, RoutedEventArgs e)
    {
        var session = managerViewModel.SelectedRecording;

        if (session == null)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                this,
                "Select a recording first.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        mainViewModel.DiscardRecording(session);

        var recordings = mainViewModel.Sessions
            .Concat(mainViewModel.ClosedSessions);

        managerViewModel.Reload(recordings);
        await managerViewModel.RefreshStorageAsync();
    }
}