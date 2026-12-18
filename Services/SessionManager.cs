using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Carbon.Models;

namespace Carbon.Services;

public partial class SessionManager : ObservableObject
{
    private readonly SessionStorageService storage;

    public ObservableCollection<RecordingSession> Sessions { get; } = new();

    [ObservableProperty]
    private RecordingSession? activeSession;

    partial void OnActiveSessionChanged(
    RecordingSession? oldValue,
    RecordingSession? newValue)
    {
        if (oldValue != null)
            oldValue.IsActive = false;

        if (newValue != null)
            newValue.IsActive = true;
    }

    public SessionManager(SessionStorageService storage)
    {
        this.storage = storage;
    }

    // Restore previous sessions

    public void Initialise()
    {
        if (Sessions.Count > 0)
            return;

        // Temporary demonstration session

        var demoMetadata = new RecordingSessionMetadata
        {
            Name = "Demo Audio",
            SampleRate = 48000,
            Channels = 2,
            FrameCount = 48000L * 30
        };

        var demoSession = new RecordingSession(demoMetadata, string.Empty)
        {
            IsDemo = true
        };

        Sessions.Add(demoSession);

        // Restore actual sessions

        foreach (var session in storage.LoadSessions())
        {
            Sessions.Add(session);
        }

        ActiveSession = Sessions[0];
    }

    // Create new recording

    public RecordingSession CreateSession()
    {
        if (Sessions.Any(session => session.IsRecording))
            throw new InvalidOperationException(
                "Stop the current recording before creating another.");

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

    // Next recording

    public void NextSession()
    {
        if (ActiveSession == null || Sessions.Count < 2)
            return;

        int index = Sessions.IndexOf(ActiveSession);
        int nextIndex = (index + 1) % Sessions.Count;

        SwitchSession(Sessions[nextIndex]);
    }

    // Previous recording

    public void PreviousSession()
    {
        if (ActiveSession == null || Sessions.Count < 2)
            return;

        int index = Sessions.IndexOf(ActiveSession);
        int previousIndex = (index - 1 + Sessions.Count) % Sessions.Count;

        SwitchSession(Sessions[previousIndex]);
    }

    // Persist all open sessions

    public void SaveAllMetadata()
    {
        foreach (var session in Sessions)
        {
            storage.SaveMetadata(session);
        }
    }

    // Generate unique untitled names

    private string GetNextSessionName()
    {
        int number = 1;

        while (Sessions.Any(session => session.Name == $"Untitled {number}"))
        {
            number++;
        }

        return $"Untitled {number}";
    }
}