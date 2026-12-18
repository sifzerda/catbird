using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Carbon.Models;

public partial class RecordingSession : ObservableObject
{
    public Guid Id { get; }

    public bool IsDemo { get; init; }

    public DateTimeOffset CreatedAt { get; }

    public string SessionDirectory { get; }

    public string AudioPath => Path.Combine(SessionDirectory, "audio.pcm");

    public string PeaksPath => Path.Combine(SessionDirectory, "waveform.peaks");

    public string EditsPath => Path.Combine(SessionDirectory, "edits.json");

    public string MetadataPath => Path.Combine(SessionDirectory, "session.json");

    // Session information

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabTitle))]
    private string name = "Untitled";

    [ObservableProperty]
    private string? projectPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabTitle))]
    private bool hasUnsavedChanges;

    [ObservableProperty]
    private bool isRecording;

    [ObservableProperty]
    private bool isActive;

    [ObservableProperty]
    private bool isOpen = true;

    // Audio format

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Duration))]
    private int sampleRate = 48000;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AudioFileSize))]
    [NotifyPropertyChangedFor(nameof(AudioFileSizeText))]
    private int channels = 2;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AudioFileSize))]
    [NotifyPropertyChangedFor(nameof(AudioFileSizeText))]
    private int bitsPerSample = 32;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Duration))]
    [NotifyPropertyChangedFor(nameof(HasAudio))]
    [NotifyPropertyChangedFor(nameof(AudioFileSize))]
    [NotifyPropertyChangedFor(nameof(AudioFileSizeText))]
    private long frameCount;

    // Workspace state

    [ObservableProperty]
    private TimeSpan currentPosition;

    [ObservableProperty]
    private TimeSpan selectionStart;

    [ObservableProperty]
    private TimeSpan selectionEnd;

    [ObservableProperty]
    private double zoomLevel = 1.0;

    [ObservableProperty]
    private double scrollPosition;

    // Computed properties

    public string TabTitle => HasUnsavedChanges ? $"{Name} *" : Name;

    public bool HasAudio => FrameCount > 0;

    public long AudioFileSize => checked(FrameCount * Channels * (BitsPerSample / 8L));

    public string AudioFileSizeText
    {
        get
        {
            long bytes = AudioFileSize;

            if (bytes >= 1073741824L)
                return $"{bytes / 1073741824d:N2} GiB";

            if (bytes >= 1048576L)
                return $"{bytes / 1048576d:N2} MiB";

            if (bytes >= 1024L)
                return $"{bytes / 1024d:N2} KiB";

            return $"{bytes} B";
        }
    }

    public TimeSpan Duration => SampleRate > 0
        ? TimeSpan.FromSeconds((double)FrameCount / SampleRate)
        : TimeSpan.Zero;

    public bool RequiresRecovery { get; private set; }

    public RecordingSession(
        RecordingSessionMetadata metadata,
        string sessionDirectory)
    {
        Id = metadata.Id;
        CreatedAt = metadata.CreatedAt;
        SessionDirectory = sessionDirectory;

        Name = metadata.Name;
        ProjectPath = metadata.ProjectPath;
        HasUnsavedChanges = metadata.HasUnsavedChanges;
        IsOpen = metadata.IsOpen;

        SampleRate = metadata.SampleRate;
        Channels = metadata.Channels;
        BitsPerSample = metadata.BitsPerSample;
        FrameCount = metadata.FrameCount;

        CurrentPosition = TimeSpan.FromSeconds(metadata.CursorPosition);
        SelectionStart = TimeSpan.FromSeconds(metadata.SelectionStart);
        SelectionEnd = TimeSpan.FromSeconds(metadata.SelectionEnd);

        ZoomLevel = metadata.ZoomLevel;
        ScrollPosition = metadata.ScrollPosition;

        RequiresRecovery = metadata.WasRecording;
    }

    public RecordingSessionMetadata ToMetadata()
    {
        return new RecordingSessionMetadata
        {
            Id = Id,
            Name = Name,
            ProjectPath = ProjectPath,

            CreatedAt = CreatedAt,
            ModifiedAt = DateTimeOffset.UtcNow,

            SampleRate = SampleRate,
            Channels = Channels,
            BitsPerSample = BitsPerSample,
            FrameCount = FrameCount,

            HasUnsavedChanges = HasUnsavedChanges,
            IsOpen = IsOpen,
            WasRecording = IsRecording || RequiresRecovery,

            CursorPosition = CurrentPosition.TotalSeconds,
            SelectionStart = SelectionStart.TotalSeconds,
            SelectionEnd = SelectionEnd.TotalSeconds,

            ZoomLevel = ZoomLevel,
            ScrollPosition = ScrollPosition
        };
    }
}