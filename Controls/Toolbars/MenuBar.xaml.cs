using System.Windows;
using System.Windows.Controls;

namespace Carbon.Controls.Toolbars;

public partial class MenuBar : UserControl
{
    public MenuBar()
    {
        InitializeComponent();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Window.GetWindow(this)?.Close();
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Carbon\n\nStereo Audio Recorder & Editor\n\nDeveloped by sifzerda",
            "About Carbon",
            MessageBoxButton.OK,
            MessageBoxImage.Information
        );
    }
}