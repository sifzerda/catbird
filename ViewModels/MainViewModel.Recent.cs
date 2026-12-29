using System.IO;
using System.Windows;
using Catbird.Models;
using Catbird.Services;
using Catbird.Views;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private RecentHistory? history;
    internal RecentHistory History => history ??= new RecentHistory(settingsService.SettingsDirectory);
    internal bool RecentAvailable => !IsSessionBusy;
    internal IEnumerable<RecordingSession> RecentRecordings =>
        History.Recordings.Select(id => Sessions.Concat(ClosedSessions).FirstOrDefault(s => s.Id == id))
            .OfType<RecordingSession>().Where(s => s.HasAudio && !s.IsDemo);

    private void RememberRecording(RecordingSession? session)
    {
        if (session is { HasAudio: true, IsDemo: false, IsRecording: false })
            History.Touch(session.Id);
    }

    internal void OpenRecentRecording(RecordingSession session)
    {
        if (IsSessionBusy) return;
        if (!File.Exists(session.AudioPath))
        {
            CatbirdDialog.ShowMessage("The audio file is unavailable. Check the recording storage location.", "Catbird - Recent Recording");
            return;
        }
        if (OpenManagedRecording(session)) RememberRecording(session);
    }

    internal async Task OpenRecentProjectAsync(string path)
    {
        if (IsSessionBusy) return;
        var session = Sessions.Concat(ClosedSessions).FirstOrDefault(s =>
            string.Equals(s.ProjectPath, path, StringComparison.OrdinalIgnoreCase) && File.Exists(s.AudioPath));
        if (session != null)
        {
            if (OpenManagedRecording(session)) History.Touch(path);
            return;
        }
        if (await Task.Run(() => File.Exists(path)))
        {
            if (!IsSessionBusy) await OpenProjectPathAsync(path);
            return;
        }
        if (CatbirdDialog.ShowMessage($"Project unavailable. Remove this entry from Recent?\n\n{path}",
            "Catbird - Recent Project", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes && !History.Forget(path))
            StatusMessage = "Could not save recent history";
    }

    internal void ClearRecentHistory()
    {
        if (CatbirdDialog.ShowMessage("Clear both recent lists? Your recordings and project files will be kept.",
            "Catbird - Clear History", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes)
            StatusMessage = History.Clear() ? "Recent history cleared" : "Could not clear recent history on disk";
    }
}
