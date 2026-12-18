using Carbon.Utilities;
using Carbon.ViewModels;
using System.ComponentModel;
using System.IO;
using System.Windows;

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

#if DEBUG

    private static void RunAudioStorageTest()
    {
        try
        {
            string result = AudioStorageTest.Run();

            MessageBox.Show(
                result,
                "Carbon - Audio Storage Test",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.ToString(),
                "Carbon - Audio Storage Test Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

#endif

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
        if (viewModel.IsGeneratingTestAudio)
        {
            e.Cancel = true;

            MessageBox.Show(
                "Please wait for the test recording to finish.",
                "Carbon",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }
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