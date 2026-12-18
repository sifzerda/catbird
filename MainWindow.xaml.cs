using System.ComponentModel;
using System.IO;
using System.Windows;
using Carbon.ViewModels;

namespace Carbon;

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

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (viewModel.SessionLoadErrors.Count == 0)
            return;

        string details = string.Join(
            Environment.NewLine,
            viewModel.SessionLoadErrors);

        MessageBox.Show(
            $"Some previous sessions could not be restored.\n\n{details}",
            "Carbon - Session Recovery",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        try
        {
            viewModel.SaveSessions();
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            e.Cancel = true;

            MessageBox.Show(
                $"Carbon could not preserve your sessions.\n\n{ex.Message}",
                "Unable to Save Sessions",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}