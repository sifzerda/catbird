using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Catbird.Services;

public enum DiagnosticEvent
{
    Started, Exited, Recording, RecordingDevice, RecordingStorage, Playback,
    DeviceDiscovery, Import, ImportBatch, Export, SaveProject, OpenProject, Unhandled
}

public sealed class DiagnosticLog
{
    public const int MaxBytes = 256 * 1024;
    private readonly object gate = new();
    private readonly string folder;
    private string Current => Path.Combine(folder, "events.jsonl");
    private string Previous => Path.Combine(folder, "previous.jsonl");
    private bool writeFailed;

    public static DiagnosticLog Local { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catbird", "Logs"));

    public DiagnosticLog(string directory) => folder = directory;

    private enum Severity { Info, Warning, Error, Fatal }
    private enum Failure { None, Access, InvalidData, FileMissing, IO, Device, Unsupported, Argument, Other }
    private sealed record Entry(DateTimeOffset Utc, Severity Level, DiagnosticEvent Event, Failure Category, int Code);
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private static Failure Classify(Exception? error) => error switch
    {
        null => Failure.None,
        UnauthorizedAccessException => Failure.Access,
        InvalidDataException => Failure.InvalidData,
        FileNotFoundException or DirectoryNotFoundException => Failure.FileMissing,
        IOException => Failure.IO,
        System.Runtime.InteropServices.COMException => Failure.Device,
        NotSupportedException => Failure.Unsupported,
        ArgumentException => Failure.Argument,
        _ => Failure.Other
    };

    // Only lifecycle and error handlers call this. Never log from audio callbacks.
    public bool Write(DiagnosticEvent kind, Exception? error = null)
    {
        if (error is OperationCanceledException && kind != DiagnosticEvent.Unhandled) return true;
        lock (gate)
        {
            try
            {
                var level = kind == DiagnosticEvent.Unhandled ? Severity.Fatal :
                    error != null ? Severity.Error :
                    kind is DiagnosticEvent.Started or DiagnosticEvent.Exited ? Severity.Info : Severity.Warning;
                var entry = new Entry(DateTimeOffset.UtcNow, level, kind, Classify(error), error?.HResult ?? 0);
                string line = JsonSerializer.Serialize(entry, Options) + "\n";
                Directory.CreateDirectory(folder);
                var file = new FileInfo(Current);
                if (file.Exists && file.Length + Encoding.UTF8.GetByteCount(line) > MaxBytes)
                    File.Move(Current, Previous, true);
                File.AppendAllText(Current, line);
                return true;
            }
            catch (Exception)
            {
                writeFailed = true;
                return false;
            }
        }
    }

    public string Report()
    {
        lock (gate)
        {
            var report = new StringBuilder();
            report.AppendLine($"Catbird {typeof(DiagnosticLog).Assembly.GetName().Version}");
            report.AppendLine($"Windows {Environment.OSVersion.Version} | .NET {Environment.Version} | {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
            report.AppendLine("Last 50 events (UTC)");
            if (writeFailed) report.AppendLine("Some log entries could not be saved.");
            var recent = new Queue<Entry>(50);
            int skipped = 0;
            foreach (string path in new[] { Previous, Current })
            {
                try
                {
                    var file = new FileInfo(path);
                    if (!file.Exists) continue;
                    if (file.Length > MaxBytes) { skipped++; continue; }
                    foreach (string line in File.ReadLines(path))
                    {
                        try
                        {
                            var item = JsonSerializer.Deserialize<Entry>(line, Options);
                            if (item == null) { skipped++; continue; }
                            if (recent.Count == 50) recent.Dequeue();
                            recent.Enqueue(item);
                        }
                        catch (JsonException) { skipped++; }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
            }
            if (skipped > 0) report.AppendLine("Unreadable entries or files were skipped.");
            foreach (var item in recent)
                report.AppendLine($"{item.Utc.UtcDateTime:yyyy-MM-dd HH:mm:ss}  {item.Level}  {item.Event}  {item.Category}  0x{item.Code:X8}");
            return report.ToString();
        }
    }
}
