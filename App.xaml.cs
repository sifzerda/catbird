using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Catbird.Services;

namespace Catbird;

public partial class App : Application
{
    private LaunchGate? gate;

    protected override void OnStartup(StartupEventArgs e)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Windows user ID unavailable.");
        gate = new LaunchGate($@"Local\Catbird.Launch.{sid}");
        if (!gate.IsPrimary)
        {
            gate.Dispose();
            gate = null;
            Shutdown(0);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            DiagnosticLog.Local.Write(DiagnosticEvent.Unhandled, args.ExceptionObject as Exception);
        DiagnosticLog.Local.Write(DiagnosticEvent.Started);
        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        gate.Listen(() =>
        {
            if (!Dispatcher.HasShutdownStarted)
                _ = Dispatcher.InvokeAsync(() => BringForward(window), DispatcherPriority.Normal);
        });
        window.Show();
    }

    private void BringForward(Window window)
    {
        if (gate == null || Dispatcher.HasShutdownStarted || !window.IsVisible) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        if (IsIconic(handle)) ShowWindow(handle, 9); // SW_RESTORE preserves maximised state.
        var popup = GetLastActivePopup(handle);
        var target = popup != IntPtr.Zero && IsWindowVisible(popup) ? popup : handle;
        if (!SetForegroundWindow(target)) FlashWindow(handle, true);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (gate?.IsPrimary == true) DiagnosticLog.Local.Write(DiagnosticEvent.Exited);
            base.OnExit(e);
        }
        finally
        {
            gate?.Dispose();
            gate = null;
        }
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool FlashWindow(IntPtr window, bool invert);
}
