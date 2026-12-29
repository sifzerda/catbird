using System.IO;
using System.Windows;
using Catbird.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly ProjectFileService projectFileService = new();

    [ObservableProperty]
    private bool isProjectBusy;

    // Save

    [RelayCommand]
    private async Task SaveProjectAsync()
    {
        await SaveCurrentProjectAsync(false);
    }

    // Save As

    [RelayCommand]
    private async Task SaveProjectAsAsync()
    {
        await SaveCurrentProjectAsync(true);
    }

    // Shared save operation

    private async Task<bool> SaveCurrentProjectAsync(bool saveAs)
    {
        var session = ActiveSession;

        if (session == null || IsSessionBusy || IsProjectBusy)
            return false;

        if (!session.HasAudio || !File.Exists(session.AudioPath))
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(
                "This recording contains no audio.",
                "Catbird",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return false;
        }

        string? destination = session.ProjectPath;

        if (saveAs || string.IsNullOrWhiteSpace(destination))
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save Catbird Project",
                Filter = "Catbird Project (*.catbird)|*.catbird",
                DefaultExt = ".catbird",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = GetSafeProjectName(session.Name)
            };

            if (dialog.ShowDialog(Application.Current.MainWindow) != true)
                return false;

            destination = dialog.FileName;
        }

        try
        {
            string fullPath = Path.GetFullPath(destination);

            if (sessionStorage.Folders.Contains(fullPath))
            {
                throw new InvalidOperationException(
                    "Choose a location outside Catbird's internal session storage.");
            }

            if (!string.Equals(
                Path.GetExtension(fullPath),
                ".catbird",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Catbird projects must use the .catbird extension.");
            }

            IsProjectBusy = true;

            SaveWorkspaceState();

            StatusMessage = "Saving project...";

            var editing = editManager.GetOrCreate(session);
            if (!editing.IsOriginal || editing.CanUndo || editing.CanRedo ||
                editing.HasUnsavedEdits || File.Exists(session.EditsPath))
                Catbird.Services.Audio.Editing.EditStore.Save(session, editing);

            await projectFileService.SaveAsync(session, fullPath);
            if (editing.HasUnsavedEdits) editing.MarkSaved();

            session.ProjectPath = fullPath;
            session.HasUnsavedChanges = false;

            sessionStorage.SaveMetadata(session);

            History.Touch(fullPath);
            StatusMessage = "Project saved";

            return true;
        }
        catch (Exception ex)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.SaveProject, ex);
            StatusMessage = "Unable to save project";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                ex.Message,
                "Catbird - Save Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            return false;
        }
        finally
        {
            IsProjectBusy = false;
        }
    }

    // Open project

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        if (IsSessionBusy || IsProjectBusy)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Open Catbird Project",
            Filter = "Catbird Project (*.catbird)|*.catbird",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(Application.Current.MainWindow) != true)
            return;

        await OpenProjectPathAsync(dialog.FileName);
    }

    [RelayCommand]
    private async Task RestoreProjectBackupAsync()
    {
        if (IsSessionBusy) return;
        var picker = new OpenFileDialog
        {
            Title = "Restore a backup as a separate recording (timestamps in UTC)",
            Filter = "Catbird backups (*.cbbackup)|*.cbbackup",
            CheckFileExists = true
        };
        if (ActiveSession?.ProjectPath is string project && !string.IsNullOrWhiteSpace(project))
        {
            string folder = ProjectBackups.Folder(project);
            if (Directory.Exists(folder)) picker.InitialDirectory = folder;
        }
        if (picker.ShowDialog(Application.Current.MainWindow) == true && !IsSessionBusy)
            await OpenProjectPathAsync(picker.FileName, restore: true);
    }

    private async Task OpenProjectPathAsync(string path, bool restore = false)
    {
        try
        {
            IsProjectBusy = true;

            SaveWorkspaceState();

            StatusMessage = "Opening project...";

            var session = restore
                ? await ProjectBackups.RestoreAsync(path, SessionStorageDirectory)
                : await projectFileService.OpenAsync(path, SessionStorageDirectory);

            sessionManager.ImportSession(session);
            if (restore) StatusMessage = "Backup restored as a separate recording. Save to choose a project file.";
            else History.Touch(path);
        }
        catch (Exception ex)
        {
            global::Catbird.Services.DiagnosticLog.Local.Write(global::Catbird.Services.DiagnosticEvent.OpenProject, ex);
            StatusMessage = "Unable to open project";

            global::Catbird.Views.CatbirdDialog.ShowMessage(
                ex.Message,
                "Catbird - Open Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsProjectBusy = false;
        }
    }

    // Generate a valid suggested filename

    private static string GetSafeProjectName(string name)
    {
        foreach (char character in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(character, '_');
        }

        return name;
    }
}
