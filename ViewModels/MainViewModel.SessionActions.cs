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
    private void CloseSession(RecordingSession? session)
    {
        session ??= ActiveSession;

        if (session == null || IsSessionBusy)
            return;

        if (session.HasUnsavedChanges)
        {
            var result = MessageBox.Show(
                Application.Current.MainWindow,
                $"Keep \"{session.Name}\" for later?\n\n" +
                "The recording will be closed and its audio retained on disk.\n\n" +
                "Use File > Reopen Closed Recording to restore it.",
                "Catbird - Close Recording",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question,
                MessageBoxResult.Cancel);

            if (result != MessageBoxResult.OK)
                return;
        }

        try
        {
            SaveWorkspaceState();

            sessionManager.CloseSession(session);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            ShowSessionError(ex);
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
        MessageBox.Show(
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