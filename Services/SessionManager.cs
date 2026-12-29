using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Catbird.Models;
using Catbird.Services.Audio;

namespace Catbird.Services;

public partial class SessionManager : ObservableObject
{
    private readonly SessionStorageService storage;
    private SessionCleanupService CleanupFor(RecordingSession session)
    {
        string? parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(session.SessionDirectory));
        string root = storage.Folders.Roots.FirstOrDefault(path =>
            string.Equals(parent, path, StringComparison.OrdinalIgnoreCase))
            ?? throw new System.IO.IOException("Unknown recording storage location.");
        return new SessionCleanupService(root);
    }
    private readonly RecordingRecoveryService recoveryService = new();

    public List<RecoveryResult> RecoveryResults { get; } = new();

    // Notify dependent services when a recording is permanently removed
    public event Action<Guid>? SessionDiscarded;

    public ObservableCollection<RecordingSession> Sessions { get; } = new();

    public ObservableCollection<RecordingSession> ClosedSessions { get; } = new();

    [ObservableProperty]
    private RecordingSession? activeSession;

    public SessionManager(SessionStorageService storage)
    {
        this.storage = storage;
    }

    // Active tab highlighting

    partial void OnActiveSessionChanged(RecordingSession? oldValue, RecordingSession? newValue)
    {
        if (oldValue != null)
            oldValue.IsActive = false;

        if (newValue != null)
            newValue.IsActive = true;
    }

    // Restore sessions

    public void Initialise()
    {
        if (Sessions.Count > 0 || ClosedSessions.Count > 0)
            return;

        RecoveryResults.Clear();

        foreach (var session in storage.LoadSessions())
        {
            var result = recoveryService.Inspect(session);

            if (result != null)
            {
                RecoveryResults.Add(result);

                if (result.Recovered && !result.RequiresAttention)
                {
                    try
                    {
                        storage.SaveMetadata(session);
                    }
                    catch (Exception ex) when (
                        ex is System.IO.IOException ||
                        ex is UnauthorizedAccessException)
                    {
                        session.RequiresRecovery = true;

                        session.RecoveryMessage =
                            $"Unable to save recovered metadata: {ex.Message}";

                        storage.LoadErrors.Add(session.RecoveryMessage);
                    }
                }
            }

            if (session.IsOpen || session.RequiresRecovery)
            {
                session.IsOpen = true;

                Sessions.Add(session);
            }
            else
            {
                ClosedSessions.Add(session);
            }
        }

        if (Sessions.Count == 0)
        {
            CreateSession();
            return;
        }

        ActiveSession = Sessions.FirstOrDefault(
            session => session.RequiresRecovery) ?? Sessions[0];
    }

    // Create recording

    public RecordingSession CreateSession()
    {
        if (Sessions.Any(session => session.IsRecording))
            throw new InvalidOperationException("Stop recording before creating another session.");

        if (ActiveSession != null)
            storage.SaveMetadata(ActiveSession);

        string name = GetNextSessionName();

        var session = storage.CreateSession(name);

        Sessions.Add(session);

        ActiveSession = session;

        return session;
    }

    // Switch recording

    public void SwitchSession(RecordingSession session)
    {
        if (!Sessions.Contains(session) || session == ActiveSession)
            return;

        if (Sessions.Any(item => item.IsRecording))
            return;

        if (ActiveSession != null)
            storage.SaveMetadata(ActiveSession);

        ActiveSession = session;
    }

    // Close recording without deleting audio

    public void CloseSession(RecordingSession session)
    {
        if (!Sessions.Contains(session))
            return;

        if (Sessions.Any(item => item.IsRecording))
            return;

        int index = Sessions.IndexOf(session);

        bool wasActive = session == ActiveSession;

        session.IsOpen = false;

        try
        {
            storage.SaveMetadata(session);
        }
        catch
        {
            session.IsOpen = true;
            throw;
        }

        Sessions.Remove(session);

        ClosedSessions.Add(session);

        if (wasActive)
        {
            ActiveSession = Sessions.Count > 0
                ? Sessions[Math.Min(index, Sessions.Count - 1)]
                : null;
        }

        if (Sessions.Count == 0)
            CreateSession();
    }

    // Reopen a closed recording

    public void ReopenSession(RecordingSession session)
    {
        if (!ClosedSessions.Contains(session))
            return;

        if (Sessions.Any(item => item.IsRecording))
            return;

        if (ActiveSession != null)
            storage.SaveMetadata(ActiveSession);

        session.IsOpen = true;

        try
        {
            storage.SaveMetadata(session);
        }
        catch
        {
            session.IsOpen = false;
            throw;
        }

        ClosedSessions.Remove(session);

        Sessions.Add(session);

        ActiveSession = session;
    }

    // Next tab

    public void NextSession()
    {
        if (ActiveSession == null || Sessions.Count < 2)
            return;

        int index = Sessions.IndexOf(ActiveSession);

        SwitchSession(Sessions[(index + 1) % Sessions.Count]);
    }

    // Previous tab

    public void PreviousSession()
    {
        if (ActiveSession == null || Sessions.Count < 2)
            return;

        int index = Sessions.IndexOf(ActiveSession);

        SwitchSession(Sessions[(index - 1 + Sessions.Count) % Sessions.Count]);
    }

    // Persist open sessions

    public void SaveAllMetadata()
    {
        foreach (var session in Sessions)
        {
            storage.SaveMetadata(session);
        }
    }

    // Generate unique recording name

    private string GetNextSessionName()
    {
        var used = Sessions.Concat(ClosedSessions).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        for (int number = 1; ; number++)
        {
            string candidate = $"Untitled {number}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    // Import a saved Catbird project

    public void ImportSession(RecordingSession session)
    {
        if (Sessions.Any(item => item.IsRecording))
            throw new InvalidOperationException(
                "Stop recording before opening a project.");

        if (ActiveSession != null)
            storage.SaveMetadata(ActiveSession);

        session.IsOpen = true;

        storage.SaveMetadata(session);

        Sessions.Add(session);

        ActiveSession = session;
    }

    // Calculate recording storage

    public long GetSessionSize(RecordingSession session)
    {
        return CleanupFor(session).GetSessionSize(session);
    }

    // Permanently discard recording

    public void DiscardSession(RecordingSession session)
    {
        bool isOpen = Sessions.Contains(session);
        bool isClosed = ClosedSessions.Contains(session);

        if (!isOpen && !isClosed)
            return;

        if (Sessions.Any(item => item.IsRecording))
            throw new InvalidOperationException(
                "Stop recording before discarding a session.");

        if (session.IsRecording)
            throw new InvalidOperationException(
                "Cannot discard an active recording.");

        int index = Sessions.IndexOf(session);

        bool wasActive = session == ActiveSession;

        try
        {
            CleanupFor(session).Discard(session);
        }
        catch
        {
            if (!System.IO.Directory.Exists(session.SessionDirectory))
                RemoveDiscardedSession(session, index, wasActive);

            throw;
        }

        RemoveDiscardedSession(session, index, wasActive);
    }

    // Remove discarded recording from collections

    private void RemoveDiscardedSession(
        RecordingSession session,
        int index,
        bool wasActive)
    {
        Sessions.Remove(session);

        ClosedSessions.Remove(session);
        SessionDiscarded?.Invoke(session.Id);

        if (wasActive)
        {
            ActiveSession = Sessions.Count > 0
                ? Sessions[Math.Clamp(index, 0, Sessions.Count - 1)]
                : null;
        }

        if (Sessions.Count == 0)
            CreateSession();
    }
}