using System.Diagnostics;
using System.Windows;
using Catbird.Models;
using Catbird.Services.Audio;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private RecordingDiagnosticsService? recordingDiagnostics;

    private RecordingSession? diagnosticsSession;

    // Store the latest recording diagnostics

    private void RegisterRecordingDiagnostics(
        RecordingSession session,
        RecordingDiagnosticsService diagnostics)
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
            MessageBox.Show(
                "No recording diagnostics are available yet.",
                "Catbird - Recording Diagnostics",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        try
        {
            var stats = diagnostics.GetStatistics(session.SampleRate);

            long available =
                audioStorageService.GetAvailableStorage(session);

            TimeSpan remaining =
                audioStorageService.GetRemainingRecordingTime(session);

            using var process = Process.GetCurrentProcess();

            double workingMemory =
                process.WorkingSet64 / (1024.0 * 1024.0);

            double managedMemory =
                GC.GetTotalMemory(false) / (1024.0 * 1024.0);

            double availableGiB =
                available / (1024.0 * 1024.0 * 1024.0);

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

                $"STORAGE\n\n" +
                $"Available: {availableGiB:N2} GiB\n" +
                $"Remaining recording time: {remaining.TotalHours:N2} hours\n\n" +

                $"MEMORY\n\n" +
                $"Application working set: {workingMemory:N2} MiB\n" +
                $"Managed memory: {managedMemory:N2} MiB";

            MessageBox.Show(
                report,
                "Catbird - Recording Diagnostics",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Catbird - Diagnostics Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}