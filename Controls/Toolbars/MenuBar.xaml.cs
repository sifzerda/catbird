using System.Windows;
using System.Windows.Controls;

namespace Catbird.Controls.Toolbars;

public partial class MenuBar : UserControl
{
    public MenuBar()
    {
        InitializeComponent();
    }

    private void Recent_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || e.OriginalSource != menu ||
            DataContext is not Catbird.ViewModels.MainViewModel vm) return;

        var entries = new List<Control>();
        MenuItem Label(string text) => new MenuItem { Header = text, IsEnabled = false };
        MenuItem Entry(string text, string tip) => new MenuItem
        {
            Header = new TextBlock { Text = text, MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis },
            ToolTip = tip, IsEnabled = vm.RecentAvailable
        };

        entries.Add(Label("Recordings"));
        var sessions = vm.RecentRecordings.ToArray();
        if (sessions.Length == 0) entries.Add(Label("No recent recordings"));
        foreach (var session in sessions)
        {
            var item = Entry(session.Name, session.Name);
            item.Click += (_, _) => vm.OpenRecentRecording(session);
            entries.Add(item);
        }
        entries.Add(new Separator());
        entries.Add(Label("Projects"));
        if (vm.History.Projects.Count == 0) entries.Add(Label("No recent projects"));
        foreach (string path in vm.History.Projects)
        {
            var item = Entry(System.IO.Path.GetFileName(path), path);
            item.Click += async (_, _) => await vm.OpenRecentProjectAsync(path);
            entries.Add(item);
        }
        entries.Add(new Separator());
        var clear = new MenuItem { Header = "Clear Recent History...",
            IsEnabled = vm.History.Recordings.Count + vm.History.Projects.Count > 0 };
        clear.Click += (_, _) => vm.ClearRecentHistory();
        entries.Add(clear);
        int previous = menu.Items.Count;
        foreach (var entry in entries) menu.Items.Add(entry);
        while (previous-- > 0) menu.Items.RemoveAt(0);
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