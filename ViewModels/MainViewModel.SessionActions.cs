using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Catbird.Models;
using Catbird.Views;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<RecordingSession> ClosedSessions => sessionManager.ClosedSessions;

    private bool IsSessionBusy => IsRecording || IsPlaying || IsGeneratingTestAudio || IsProjectBusy;

    [RelayCommand]
    private void ShowRecordingStorage()
    {
        if (IsSessionBusy)
        {
            StatusMessage = "Stop playback or recording and finish current operations before managing storage.";
            return;
        }
        var window = new SessionSpaceWindow(sessionStorage.Folders.Roots.ToArray(),
            Sessions.Concat(ClosedSessions).ToArray()) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }

    // Rename recording

    [RelayCommand]
    private void RenameSession(RecordingSession? session)
    {
        session ??= ActiveSession;

        if (session == null || IsSessionBusy)
            return;

        var dialog = new RenameSessionWindow(session.Name)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() != true)
            return;

        string previousName = session.Name;
        bool previousUnsavedState = session.HasUnsavedChanges;

        if (dialog.RecordingName == previousName)
            return;

        try
        {
            if (session == ActiveSession)
                SaveWorkspaceState();

            session.Name = dialog.RecordingName;
            session.HasUnsavedChanges = true;

            sessionStorage.SaveMetadata(session);

            if (session == ActiveSession)
                ApplicationTitle = $"{session.Name} - Catbird";

            StatusMessage = "Recording renamed";
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            session.Name = previousName;
            session.HasUnsavedChanges = previousUnsavedState;

            ShowSessionError(ex);
        }
    }

    // Close recording

    [RelayCommand]
    private async Task CloseSessionAsync(RecordingSession? session)
    {
        session ??= ActiveSession;

        if (session == null || IsSessionBusy)
            return;


        try
        {
            if (session.HasUnsavedChanges)
            {
                var dialog = new UnsavedRecordingWindow(session)
                {
                    Owner = Application.Current.MainWindow
                };

                dialog.ShowDialog();

                switch (dialog.SelectedAction)
                {
                    case UnsavedRecordingAction.Cancel:
                        return;

                    case UnsavedRecordingAction.Save:

                        if (ActiveSession != session)
                        {
                            SaveWorkspaceState();

                            sessionManager.SwitchSession(session);
                        }

                        if (ActiveSession != session)
                            return;

                        bool saved = await SaveCurrentProjectAsync(false);

                        if (!saved)
                            return;

                        break;

                    case UnsavedRecordingAction.Discard:

                        DiscardRecording(session);

                        return;

                    case UnsavedRecordingAction.Keep:
                        break;

                    default:
                        return;
                }
            }

            SaveWorkspaceState();

            sessionManager.CloseSession(session);
        }
        catch (Exception ex)
        {
            ShowSessionError(ex);
        }
    }

    // Permanently discard a recording

    public bool DiscardRecording(RecordingSession session)
    {
        if (IsSessionBusy || session.IsRecording)
            return false;

        try
        {
            long bytes = sessionManager.GetSessionSize(session);

            string size = bytes >= 1073741824L
                ? $"{bytes / 1073741824d:N2} GiB"
                : $"{bytes / 1048576d:N2} MiB";

            string message =
                $"Permanently discard \"{session.Name}\"?\n\n" +
                $"Storage to reclaim: {size}\n\n" +
                "The internal recording and its editing history will be deleted.\n" +
                "Separately saved Catbird projects will be preserved.\n\n" +
                "This action cannot be undone.";

            var result = global::Catbird.Views.CatbirdDialog.ShowMessage(
                message,
                "Catbird - Permanently Discard Recording",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (result != MessageBoxResult.Yes)
                return false;

            if (ActiveSession != session)
                SaveWorkspaceState();

            sessionManager.DiscardSession(session);

            StatusMessage = "Recording discarded";

            return true;
        }
        catch (Exception ex)
        {
            ShowSessionError(ex);

            return false;
        }
    }

    // Reopen most recently closed recording

    [RelayCommand]
    private void ReopenClosedSession()
    {
        if (IsSessionBusy || ClosedSessions.Count == 0)
            return;

        try
        {
            SaveWorkspaceState();

            var session = ClosedSessions[^1];

            sessionManager.ReopenSession(session);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            ShowSessionError(ex);
        }
    }

    // Error dialogue

    private static void ShowSessionError(Exception ex)
    {
        global::Catbird.Views.CatbirdDialog.ShowMessage(
            Application.Current.MainWindow,
            ex.Message,
            "Catbird - Recording Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    // Recording storage directory

    public string SessionStorageDirectory =>
        sessionStorage.SessionsDirectory;

    // Open recording manager

    [RelayCommand]
    private void OpenRecordingManager()
    {
        if (IsSessionBusy)
            return;

        SaveWorkspaceState();

        var window = new RecordingManagerWindow(this)
        {
            Owner = Application.Current.MainWindow
        };

        window.ShowDialog();
    }

    // Open a recording from the manager

    public bool OpenManagedRecording(RecordingSession session)
    {
        if (IsSessionBusy)
            return false;

        try
        {
            SaveWorkspaceState();

            if (session.IsOpen)
            {
                sessionManager.SwitchSession(session);
            }
            else
            {
                sessionManager.ReopenSession(session);
            }

            return ActiveSession == session;
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            ShowSessionError(ex);

            return false;
        }
    }
}