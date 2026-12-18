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

        TotalStorageText = CalculateStorage();

        AvailableStorageText = GetAvailableStorage(storageDirectory);
    }

    // Search

    partial void OnSearchTextChanged(string value)
    {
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

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            if (!session.Name.Contains(
                SearchText.Trim(),
                StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return FilterIndex switch
        {
            1 => session.IsOpen,
            2 => !session.IsOpen,
            3 => session.HasUnsavedChanges,
            4 => session.RequiresRecovery,
            _ => true
        };
    }

    // Actual storage used by audio files

    private string CalculateStorage()
    {
        long totalBytes = 0;

        try
        {
            foreach (var session in Recordings)
            {
                if (File.Exists(session.AudioPath))
                {
                    totalBytes += new FileInfo(session.AudioPath).Length;
                }
            }

            return FormatBytes(totalBytes);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            return "Unavailable";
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

            return FormatBytes(drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (
            ex is IOException || ex is UnauthorizedAccessException)
        {
            return "Unavailable";
        }
    }

    // Format file size

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1099511627776L)
            return $"{bytes / 1099511627776d:N2} TiB";

        if (bytes >= 1073741824L)
            return $"{bytes / 1073741824d:N2} GiB";

        if (bytes >= 1048576L)
            return $"{bytes / 1048576d:N2} MiB";

        if (bytes >= 1024L)
            return $"{bytes / 1024d:N2} KiB";

        return $"{bytes} B";
    }

    // Refresh displayed session information

    public void Refresh()
    {
        FilteredRecordings.Refresh();

        TotalStorageText = CalculateStorage();

        AvailableStorageText = GetAvailableStorage(storageDirectory);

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