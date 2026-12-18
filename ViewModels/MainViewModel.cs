// ViewModels/MainViewModel.cs

using CommunityToolkit.Mvvm.ComponentModel;

namespace Carbon.ViewModels;

public partial class MainViewModel : ObservableObject
{
    // Application

    [ObservableProperty]
    private string applicationTitle = "Carbon";

    [ObservableProperty]
    private string statusMessage = "Ready";

    // Audio state

    [ObservableProperty]
    private bool isRecording;

    [ObservableProperty]
    private bool isPlaying;

    [ObservableProperty]
    private bool isPaused;

    [ObservableProperty]
    private bool hasAudio;

    // Playback

    [ObservableProperty]
    private double volume = 1.0;

    [ObservableProperty]
    private TimeSpan duration = TimeSpan.Zero;

    [ObservableProperty]
    private TimeSpan currentPosition = TimeSpan.Zero;

    // Selection

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDuration))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private TimeSpan selectionStart = TimeSpan.Zero;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDuration))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private TimeSpan selectionEnd = TimeSpan.Zero;

    // Computed properties

    public TimeSpan SelectionDuration => SelectionEnd - SelectionStart;

    public bool HasSelection => SelectionEnd > SelectionStart;
}