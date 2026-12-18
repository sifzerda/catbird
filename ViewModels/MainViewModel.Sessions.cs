using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Catbird.Models;
using Catbird.Services;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly SessionStorageService sessionStorage;
    private readonly SessionManager sessionManager;

    public ObservableCollection<RecordingSession> Sessions => sessionManager.Sessions;

    public RecordingSession? ActiveSession => sessionManager.ActiveSession;

    public IReadOnlyList<string> SessionLoadErrors => sessionStorage.LoadErrors;

    // Initialisation

    public MainViewModel()
    {
        sessionStorage = new SessionStorageService();
        sessionManager = new SessionManager(sessionStorage);

        sessionManager.PropertyChanged += SessionManager_PropertyChanged;

        sessionManager.Initialise();
    }

    // Active session changed

    private void SessionManager_PropertyChanged(
        object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SessionManager.ActiveSession))
            return;

        RestoreWorkspaceState();

        OnPropertyChanged(nameof(ActiveSession));
    }

    // Preserve workspace state

    private void SaveWorkspaceState()
    {
        if (ActiveSession == null)
            return;

        ActiveSession.CurrentPosition = CurrentPosition;
        ActiveSession.SelectionStart = SelectionStart;
        ActiveSession.SelectionEnd = SelectionEnd;
    }

    // Restore workspace state

    private void RestoreWorkspaceState()
    {
        if (ActiveSession == null)
            return;

        CurrentPosition = ActiveSession.CurrentPosition;
        SelectionStart = ActiveSession.SelectionStart;
        SelectionEnd = ActiveSession.SelectionEnd;

        SampleRate = ActiveSession.SampleRate;
        Channels = ActiveSession.Channels;

        Duration = ActiveSession.Duration;
        HasAudio = ActiveSession.HasAudio;

        ApplicationTitle = $"{ActiveSession.Name} - Catbird";

        StatusMessage = ActiveSession.HasAudio
            ? "Session loaded"
            : "Ready";
    }

    // Create recording

    [RelayCommand]
    private void NewSession()
    {
        if (IsSessionBusy)
            return;

        SaveWorkspaceState();

        sessionManager.CreateSession();
    }

    // Switch recording

    [RelayCommand]
    private void SwitchSession(RecordingSession? session)
    {
        if (session == null || IsSessionBusy)
            return;

        if (session == ActiveSession)
            return;

        SaveWorkspaceState();

        sessionManager.SwitchSession(session);
    }

    // Next tab

    [RelayCommand]
    private void NextSession()
    {
        if (IsSessionBusy)
            return;

        SaveWorkspaceState();

        sessionManager.NextSession();
    }

    // Previous tab

    [RelayCommand]
    private void PreviousSession()
    {
        if (IsSessionBusy)
            return;

        SaveWorkspaceState();

        sessionManager.PreviousSession();
    }

    // Persist metadata before closing

    public void SaveSessions()
    {
        SaveWorkspaceState();

        sessionManager.SaveAllMetadata();
    }
}