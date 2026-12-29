using System.IO;
using System.Text.Json;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunDiagnosticLogTests()
    {
        Run("Diagnostic JSON omits private text and skips cancellations", () =>
        {
            string dir = Path.Combine(TestDirectory, "log-private");
            var log = new DiagnosticLog(dir);
            log.Write(DiagnosticEvent.Export, new OperationCanceledException());
            Check(!Directory.Exists(dir), "Cancellation logged");
            Check(log.Write(DiagnosticEvent.Export, new IOException("private-name.wav")), "Write failed");
            string line = File.ReadAllText(Path.Combine(dir, "events.jsonl"));
            using var json = JsonDocument.Parse(line);
            Check(json.RootElement.GetProperty("Level").GetString() == "Error" &&
                !line.Contains("private-name") && log.Report().Contains("Export  IO"), "Unexpected export entry");
        });
        Run("Diagnostic rotation, damaged lines and bounded reports", () =>
        {
            string dir = Directory.CreateDirectory(Path.Combine(TestDirectory, "log-limit")).FullName;
            var log = new DiagnosticLog(dir);
            string file = Path.Combine(dir, "events.jsonl");
            File.WriteAllText(file, new string('x', DiagnosticLog.MaxBytes));
            Check(log.Write(DiagnosticEvent.Started) && File.Exists(Path.Combine(dir, "previous.jsonl")), "Rotation");
            for (int i = 0; i < 51; i++) Check(log.Write(DiagnosticEvent.Playback, new IOException()), "Append");
            File.AppendAllText(file, "private-name.wav\n");
            string report = log.Report();
            Check(!report.Contains("private-name") && !report.Contains("Started") &&
                report.Split("Playback").Length == 51 && report.Contains("skipped"), "Report bounds");
        });
        Run("Unavailable diagnostic directory does not interrupt the app", () =>
        {
            string file = Path.Combine(TestDirectory, "log-blocked");
            File.WriteAllText(file, "keep");
            var log = new DiagnosticLog(file);
            Check(!log.Write(DiagnosticEvent.Started) && File.ReadAllText(file) == "keep", "Write failure");
        });
    }
}
