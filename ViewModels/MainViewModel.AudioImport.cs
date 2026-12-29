using System.IO;
using System.Windows;
using Catbird.Services.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private bool importBatchActive;
    [ObservableProperty] private int importPercent;
    [ObservableProperty] private bool importPending;
    [ObservableProperty] private string importCaption = "";
    public bool AcceptsAudioDrop => !IsSessionBusy && !ImportAudioCommand.IsRunning;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ImportAudioAsync(string[]? files, CancellationToken token)
    {
        if (IsSessionBusy)
        {
            StatusMessage = "Stop playback or recording and finish pending operations before importing.";
            return;
        }
        if (files == null)
        {
            var picker = new OpenFileDialog
            {
                Title = "Import audio into separate recordings",
                CheckFileExists = true, Multiselect = true,
                Filter = $"Audio files|{AudioImportService.Patterns}"
            };
            if (picker.ShowDialog(Application.Current.MainWindow) != true || IsSessionBusy) return;
            files = picker.FileNames;
        }
        if (files.Length == 0) return;
        var batch = new AudioImportBatch();
        int current = 0;
        bool cancelled = false;
        try
        {
            IsProjectBusy = true;
            ImportBatchActive = true;
            SaveWorkspaceState();
            await batch.RunAsync(files, async (path, number) =>
            {
                current = number;
                ImportPending = true;
                ImportPercent = 0;
                string caption = $"Importing {number} of {files.Length}   •   {Path.GetFileName(path)}";
                ImportCaption = caption;
                StatusMessage = $"Importing file {number} of {files.Length}";
                var progress = new Progress<int>(percent =>
                {
                    if (current != number || token.IsCancellationRequested) return;
                    ImportPending = false;
                    ImportPercent = percent;
                    ImportCaption = $"{percent}%   •   {caption}";
                });
                var session = await AudioImportService.ImportAsync(path, SessionStorageDirectory, token, progress);
                try
                {
                    sessionManager.ImportSession(session);
                }
                catch
                {
                    if (!Sessions.Contains(session) && !File.Exists(session.MetadataPath))
                    {
                        File.Delete(session.AudioPath);
                        Directory.Delete(session.SessionDirectory);
                    }
                    throw;
                }
                ImportPercent = 100;
                current = 0;
            }, token);
        }
        catch (OperationCanceledException) { cancelled = true; }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, "Catbird - Import Audio", MessageBoxButton.OK, MessageBoxImage.Error);
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.Import, ex);
            StatusMessage = "Import stopped.";
            return;
        }
        finally
        {
            current = 0;
            ImportBatchActive = false;
            IsProjectBusy = false;
        }
        if (batch.Failed > 0) global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.ImportBatch);
        StatusMessage = (cancelled ? "Import cancelled. " : "") +
            $"Imported {batch.Completed} of {files.Length}. Failed {batch.Failed}.";
        if (batch.Failed > 0)
            global::Catbird.Views.CatbirdDialog.ShowMessage(StatusMessage + Environment.NewLine + string.Join(Environment.NewLine, batch.Errors),
                "Catbird - Import Audio", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
