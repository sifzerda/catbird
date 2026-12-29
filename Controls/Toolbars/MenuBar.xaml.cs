using System.Windows;
using System.Windows.Controls;

namespace Catbird.Controls.Toolbars;

public partial class MenuBar : UserControl
{
    public MenuBar()
    {
        InitializeComponent();
    }

    private void Minimise_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window) SystemCommands.MinimizeWindow(window);
    }

    private void Maximise_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is not { } window) return;
        if (window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(window);
        else SystemCommands.MaximizeWindow(window);
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Window.GetWindow(this)?.Close();
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        global::Catbird.Views.CatbirdDialog.ShowMessage(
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