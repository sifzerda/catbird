using System.ComponentModel;
using System.IO;
using System.Windows;
using Catbird.ViewModels;

namespace Catbird;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;

    public MainWindow()
    {
        InitializeComponent();

        viewModel = new MainViewModel();

        DataContext = viewModel;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    // Restore previous sessions

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (viewModel.SessionLoadErrors.Count == 0)
            return;

        string details = string.Join(
            Environment.NewLine,
            viewModel.SessionLoadErrors);

        MessageBox.Show(
            this,
            $"Some previous sessions could not be restored.\n\n{details}",
            "Catbird - Session Recovery",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    // Handle application shutdown

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        // Prevent closing during project operations

        if (viewModel.IsProjectBusy)
        {
            e.Cancel = true;

            MessageBox.Show(
                this,
                "Please wait for the current project operation to finish.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        // Prevent closing during test generation

        if (viewModel.IsGeneratingTestAudio)
        {
            e.Cancel = true;

            MessageBox.Show(
                this,
                "Please wait for the test recording to finish.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        // Preserve recording sessions

        try
        {
            viewModel.SaveSessions();
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            e.Cancel = true;

            MessageBox.Show(
                this,
                $"Catbird could not preserve your sessions.\n\n{ex.Message}",
                "Unable to Save Sessions",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}