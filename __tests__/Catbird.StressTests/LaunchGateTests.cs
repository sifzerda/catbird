using System.Diagnostics;
using System.IO;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunLaunchGateTests()
    {
        static string Unique() => $@"Local\Catbird.Test.{Guid.NewGuid():N}";

        Run("Launch signal survives startup and closes with last handle", () =>
        {
            var name = Unique();
            using (var first = new LaunchGate(name))
            {
                Check(first.IsPrimary, "First launch rejected");
                using (var other = new LaunchGate(name)) Check(!other.IsPrimary, "Second launch accepted");
                using var received = new ManualResetEventSlim();
                first.Listen(received.Set);
                Check(received.Wait(TimeSpan.FromSeconds(5)), "Early request lost");
            }
            // Registered wait teardown may finish asynchronously on Windows.
            Check(SpinWait.SpinUntil(() =>
            {
                using var next = new LaunchGate(name);
                return next.IsPrimary;
            }, TimeSpan.FromSeconds(5)), "Instance marker retained");
        });

        Run("A separate process activates the existing instance", () =>
        {
            string name = Unique();
            using var first = new LaunchGate(name);
            using var received = new ManualResetEventSlim();
            first.Listen(received.Set);
            string host = Environment.ProcessPath ?? throw new IOException("Process path unavailable");
            var info = new ProcessStartInfo(host) { UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add(typeof(Program).Assembly.Location);
            info.ArgumentList.Add("--catbird-gate-probe");
            info.ArgumentList.Add(name);
            using var child = Process.Start(info) ?? throw new IOException("Probe failed to start");
            Check(child.WaitForExit(15000) && child.ExitCode == 0, "Duplicate process became primary");
            Check(received.Wait(TimeSpan.FromSeconds(5)), "Activation not received");
        });

        Run("Separate launch names stay independent", () =>
        {
            using var first = new LaunchGate(Unique());
            using var second = new LaunchGate(Unique());
            Check(first.IsPrimary && second.IsPrimary, "Independent names conflicted");
        });
    }
}
