using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using Catbird.Models;

namespace Catbird.ViewModels;

public partial class RecordingManagerViewModel : ObservableObject
{
    public ObservableCollection<RecordingSession> Recordings { get; }

    public ICollectionView FilteredRecordings { get; }

    public int RecordingCount => Recordings.Count;

    public int OpenCount => Recordings.Count(session => session.IsOpen);

    public int ClosedCount => Recordings.Count(session => !session.IsOpen);

    public int UnsavedCount => Recordings.Count(session => session.HasUnsavedChanges);

    private readonly string storageDirectory;

    [ObservableProperty]
    private string totalStorageText = string.Empty;

    [ObservableProperty]
    private string availableStorageText = string.Empty;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private RecordingSession? selectedRecording;

    [ObservableProperty]
    private int filterIndex;

    public RecordingManagerViewModel(

        IEnumerable<RecordingSession> recordings,
        string storageDirectory)
    {
        this.storageDirectory = storageDirectory;
        var orderedRecordings = recordings
            .OrderByDescending(session => session.CreatedAt)
            .ToList();

        Recordings = new ObservableCollection<RecordingSession>(
            orderedRecordings);

        FilteredRecordings = CollectionViewSource.GetDefaultView(Recordings);

        FilteredRecordings.Filter = FilterRecording;

    }

    private string query = string.Empty;

    // Search

    partial void OnSearchTextChanged(string value)
    {
        query = value?.Trim() ?? string.Empty;
        FilteredRecordings.Refresh();
    }

    // Category selection

    partial void OnFilterIndexChanged(int value)
    {
        FilteredRecordings.Refresh();
    }

    // Filter recordings

    private bool FilterRecording(object item)
    {
        if (item is not RecordingSession session)
            return false;

        if (query.Length > 0 && !session.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            return false;

        return FilterIndex switch
        {
            1 => session.IsOpen,
            2 => !session.IsOpen,
            3 => session.HasUnsavedChanges,
            4 => session.RequiresRecovery,
            _ => true
        };
    }

    private CancellationTokenSource? pendingScan;

    public void CancelScan() => pendingScan?.Cancel();

    public async Task RefreshStorageAsync()
    {
        CancelScan();
        using var scan = new CancellationTokenSource();
        pendingScan = scan;
        var paths = Recordings.Select(r => r.AudioPath).ToArray();
        TotalStorageText = AvailableStorageText = "Checking...";
        try
        {
            var result = await Task.Run(() =>
            {
                long bytes = 0;
                foreach (string path in paths)
                {
                    scan.Token.ThrowIfCancellationRequested();
                    var file = new FileInfo(path);
                    if (file.Exists) bytes = checked(bytes + file.Length);
                }
                scan.Token.ThrowIfCancellationRequested();
                return (Total: StorageSize.Format(bytes), Free: GetAvailableStorage(storageDirectory));
            }, scan.Token);
            if (scan.IsCancellationRequested) return;
            TotalStorageText = result.Total;
            AvailableStorageText = result.Free;
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or OverflowException or NotSupportedException or System.Security.SecurityException)
        {
            if (!scan.IsCancellationRequested) TotalStorageText = AvailableStorageText = "Unavailable";
        }
        finally
        {
            if (pendingScan == scan) pendingScan = null;
        }
    }

    // Available disk space

    private static string GetAvailableStorage(string directory)
    {
        try
        {
            string? root = Path.GetPathRoot(directory);

            if (string.IsNullOrWhiteSpace(root))
                return "Unavailable";

            var drive = new DriveInfo(root);

            return StorageSize.Format(drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            return "Unavailable";
        }
    }

    // Refresh displayed session information

    public void Refresh()
    {
        FilteredRecordings.Refresh();


        OnPropertyChanged(nameof(RecordingCount));
        OnPropertyChanged(nameof(OpenCount));
        OnPropertyChanged(nameof(ClosedCount));
        OnPropertyChanged(nameof(UnsavedCount));
    }

    public void Reload(IEnumerable<RecordingSession> recordings)
    {
        var ordered = recordings
            .OrderByDescending(session => session.CreatedAt)
            .ToList();

        Recordings.Clear();

        foreach (var session in ordered)
            Recordings.Add(session);

        SelectedRecording = null;

        Refresh();
    }
}