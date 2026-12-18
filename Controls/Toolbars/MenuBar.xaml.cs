using System.Windows;
using System.Windows.Controls;

namespace Catbird.Controls.Toolbars;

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
            "Catbird\n\n" +
            "Stereo Audio Recorder & Editor\n\n" +
            "Version 0.1.0\n\n" +
            "Developed by sifzerda\n" +
            "© 2026 sifzerda",
            "About Catbird",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}