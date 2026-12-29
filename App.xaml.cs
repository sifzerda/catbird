using System.Windows;

namespace Catbird;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Services.DiagnosticLog.Local.Write(Services.DiagnosticEvent.Unhandled, args.ExceptionObject as Exception);
        Services.DiagnosticLog.Local.Write(Services.DiagnosticEvent.Started);
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Services.DiagnosticLog.Local.Write(Services.DiagnosticEvent.Exited);
        base.OnExit(e);
    }
}