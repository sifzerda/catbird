using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Catbird.Views;

public partial class CatbirdDialog : Window
{
    private MessageBoxResult result;
    private readonly bool question;

    public static MessageBoxResult Dismissal(MessageBoxButton buttons) =>
        buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.No;

    public static string HeadingFor(string caption)
    {
        const string prefix = "Catbird - ";
        return caption.StartsWith(prefix, StringComparison.Ordinal) && caption.Length > prefix.Length
            ? caption[prefix.Length..] : caption;
    }

    private CatbirdDialog(string message, string caption, MessageBoxButton buttons, MessageBoxImage image)
    {
        InitializeComponent();
        Title = caption;
        result = Dismissal(buttons);
        question = buttons == MessageBoxButton.YesNo;
        bool detailed = message.Length > 450 || message.Count(c => c == '\n') > 8;
        Width = Math.Min(detailed ? 680 : 490, SystemParameters.WorkArea.Width * .93);
        MaxHeight = SystemParameters.WorkArea.Height * .84;
        Body.MaxHeight = Math.Max(64, MaxHeight - 220);
        Body.Text = message;
        Heading.Text = HeadingFor(caption);
        var (label, brush) = image switch
        {
            MessageBoxImage.Error => ("ERROR", "ErrorBrush"),
            MessageBoxImage.Warning => ("WARNING", "WarningBrush"),
            MessageBoxImage.Question => ("CONFIRMATION", "AccentBrush"),
            _ => ("INFORMATION", "AccentBrush")
        };
        Category.Text = label;
        Category.Foreground = (Brush)FindResource(brush);
        Accept.Visibility = question ? Visibility.Visible : Visibility.Collapsed;
        Safe.Content = question ? "_No" : "_OK";
        Loaded += (_, _) => Safe.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && Body.SelectionLength == 0)
            {
                e.Handled = true;
                CopyMessage(this, new RoutedEventArgs());
            }
        };
    }

    public static MessageBoxResult ShowMessage(string message, string caption,
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.Information,
        MessageBoxResult defaultResult = MessageBoxResult.None) =>
        ShowMessage(null, message, caption, buttons, image, defaultResult);

    public static MessageBoxResult ShowMessage(Window? owner, string message, string caption,
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.Information,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var app = Application.Current;
        if (app == null || app.Dispatcher.HasShutdownStarted) return Dismissal(buttons);
        if (!app.Dispatcher.CheckAccess())
            return app.Dispatcher.Invoke(() => ShowMessage(owner, message, caption, buttons, image, defaultResult));

        // Never promote a destructive action to the default.
        var dialog = new CatbirdDialog(message, caption, buttons, image);
        if (owner is not { IsVisible: true, IsEnabled: true })
            owner = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow;
        if (owner is { IsVisible: true, IsEnabled: true }) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog.result;
    }

    private void Confirm(object sender, RoutedEventArgs e)
    {
        if (question) result = MessageBoxResult.Yes;
        Close();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void CopyMessage(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Body.Text);
            CopyButton.Content = "Copied";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopyButton.Content = "Retry copy";
        }
    }
}
