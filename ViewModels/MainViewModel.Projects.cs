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
            MessageBox.Show(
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

            string sessionRoot = Path.GetFullPath(
                SessionStorageDirectory).TrimEnd(
                    Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (fullPath.StartsWith(sessionRoot, StringComparison.OrdinalIgnoreCase))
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

            await projectFileService.SaveAsync(session, fullPath);

            session.ProjectPath = fullPath;
            session.HasUnsavedChanges = false;

            sessionStorage.SaveMetadata(session);

            StatusMessage = "Project saved";

            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = "Unable to save project";

            MessageBox.Show(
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
            Filter = "Supported Projects (*.catbird;*.carbon)|*.catbird;*.carbon|" +
                     "Catbird Project (*.catbird)|*.catbird|" +
                     "Legacy Carbon Project (*.carbon)|*.carbon",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(Application.Current.MainWindow) != true)
            return;

        try
        {
            IsProjectBusy = true;

            SaveWorkspaceState();

            StatusMessage = "Opening project...";

            var session = await projectFileService.OpenAsync(
                dialog.FileName,
                SessionStorageDirectory);

            sessionManager.ImportSession(session);
        }
        catch (Exception ex)
        {
            StatusMessage = "Unable to open project";

            MessageBox.Show(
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