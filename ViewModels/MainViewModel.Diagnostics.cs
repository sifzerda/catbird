using System.Diagnostics;
using System.Windows;
using Catbird.Models;
using Catbird.Services.Audio;
using CommunityToolkit.Mvvm.Input;
using Catbird.Services.Audio.Recording;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private RecordingDiagnosticsService? recordingDiagnostics;

    private RecordingSession? diagnosticsSession;

    // Store the latest recording diagnostics

    private void RegisterRecordingDiagnostics(RecordingSession session, RecordingDiagnosticsService diagnostics)
    {
        diagnosticsSession = session;

        Volatile.Write(ref recordingDiagnostics, diagnostics);
    }

    // Display recording statistics

    [RelayCommand]
    private void ShowRecordingDiagnostics()
    {
        var diagnostics = Volatile.Read(ref recordingDiagnostics);

        var session = diagnosticsSession;

        if (diagnostics == null || session == null)
        {
            MessageBox.Show("No recording diagnostics are available yet.", "Catbird - Recording Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);

            return;
        }

        try
        {
            var stats = diagnostics.GetStatistics(session.SampleRate);

            var queue = diagnostics.RecordingQueue;

            var continuity = diagnostics.ContinuityMonitor;

            string bufferReport = string.Empty;

            if (queue != null)
            {
                bufferReport =
                    $"BUFFER PERFORMANCE\n\n" +
                    $"Queue capacity: {RecordingBufferQueue.Capacity:N0}\n" +
                    $"Queued buffers: {queue.QueuedBuffers:N0}\n" +
                    $"Maximum queued buffers: {queue.MaximumQueuedBuffers:N0}\n" +
                    $"Current utilisation: {queue.QueueUsage:P2}\n" +
                    $"Maximum utilisation: {queue.MaximumQueueUsage:P2}\n" +
                    $"Buffer overflows: {queue.OverflowCount:N0}\n\n";
            }

            string continuityReport = string.Empty;

            if (continuity != null)
            {
                double missingMilliseconds = continuity.EstimatedMissingFrames * 1000.0 / session.SampleRate;

                continuityReport =
                    $"AUDIO CONTINUITY\n\n" +
                    $"Discontinuities: {continuity.Discontinuities:N0}\n" +
                    $"Estimated missing frames: {continuity.EstimatedMissingFrames:N0}\n" +
                    $"Estimated gap duration: {missingMilliseconds:F2} ms\n" +
                    $"Timing errors: {continuity.TimestampErrors:N0}\n" +
                    $"Device position resets: {continuity.PositionResets:N0}\n\n";
            }
            else
            {
                continuityReport = "AUDIO CONTINUITY\n\n" + "Device position monitoring unavailable for MME.\n\n";
            }

            string health;

            if (queue == null)
                health = "Waiting for recording engine";
            else if (queue.OverflowCount > 0)
                health = "Buffer overflow detected";
            else if (continuity?.Discontinuities > 0)
                health = "Possible recording interruption";
            else if (continuity?.TimestampErrors > 0)
                health = "Device timing warning";
            else if (queue.MaximumQueueUsage >= 0.80)
                health = "High buffer utilisation";
            else
                health = "No monitored issues detected";

            long available = audioStorageService.GetAvailableStorage(session);

            TimeSpan remaining = audioStorageService.GetRemainingRecordingTime(session);

            using var process = Process.GetCurrentProcess();

            double workingMemory = process.WorkingSet64 / (1024.0 * 1024.0);
            double managedMemory = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
            double availableGiB = available / (1024.0 * 1024.0 * 1024.0);

            string report =
                $"RECORDING\n\n" +
                $"Name: {session.Name}\n" +
                $"Duration: {stats.Duration:hh\\:mm\\:ss\\.fff}\n" +
                $"Sample rate: {session.SampleRate:N0} Hz\n" +
                $"Channels: {session.Channels}\n" +
                $"Frames written: {stats.FramesWritten:N0}\n" +
                $"Audio size: {stats.SizeMiB:N2} MiB\n" +
                $"Audio data rate: {stats.DataRateKiB:N2} KiB/s\n\n" +

                $"WRITE PERFORMANCE\n\n" +
                $"Write operations: {stats.WriteOperations:N0}\n" +
                $"Average write: {stats.AverageWriteMilliseconds:F3} ms\n" +
                $"Slowest write: {stats.MaximumWriteMilliseconds:F3} ms\n" +
                $"Writes over 50 ms: {stats.SlowWrites:N0}\n\n" +

                bufferReport +

continuityReport +

$"RECORDING HEALTH\n\n" +
$"{health}\n\n" +

                $"STORAGE\n\n" +
                $"Available: {availableGiB:N2} GiB\n" +
                $"Remaining recording time: {remaining.TotalHours:N2} hours\n\n" +

                $"MEMORY\n\n" +
                $"Application working set: {workingMemory:N2} MiB\n" +
                $"Managed memory: {managedMemory:N2} MiB";

            MessageBox.Show(report, "Catbird - Recording Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Catbird - Diagnostics Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}