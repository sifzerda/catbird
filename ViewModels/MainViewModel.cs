// ViewModels/MainViewModel.cs

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Threading.Channels;

namespace Catbird.ViewModels;

public partial class MainViewModel : ObservableObject
{
    // Application

    [ObservableProperty]
    private string applicationTitle = "Catbird";

    [ObservableProperty]
    private string statusMessage = "Ready";

    // Audio state

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeDevices))]
    private bool isRecording;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeDevices))]
    private bool isPlaying;

    [ObservableProperty]
    private bool isPaused;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    private bool hasAudio;

    // Audio format

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedFrames))]
    private int sampleRate = 48000;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChannelDescription))]
    private int channels = 2;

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
    [NotifyPropertyChangedFor(nameof(SelectedFrames))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private TimeSpan selectionStart = TimeSpan.Zero;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDuration))]
    [NotifyPropertyChangedFor(nameof(SelectedFrames))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private TimeSpan selectionEnd = TimeSpan.Zero;

    // Computed properties

    public TimeSpan SelectionDuration =>
        SelectionEnd > SelectionStart
            ? SelectionEnd - SelectionStart
            : TimeSpan.Zero;

    public bool HasSelection => SelectionEnd > SelectionStart;

    public long SelectedFrames =>
        Math.Max(0L,
            (long)Math.Round(SelectionEnd.TotalSeconds * SampleRate) -
            (long)Math.Round(SelectionStart.TotalSeconds * SampleRate));

    public string ChannelDescription => Channels switch
    {
        1 => "Mono",
        2 => "Stereo",
        _ => $"{Channels} channels"
    };

    // Selection commands

    [RelayCommand(CanExecute = nameof(HasAudio))]
    private void SelectAll()
    {
        SelectionStart = TimeSpan.Zero;
        SelectionEnd = Duration;
        CurrentPosition = TimeSpan.Zero;
    }

    [RelayCommand]
    private void ClearSelection()
    {
        SelectionStart = CurrentPosition;
        SelectionEnd = CurrentPosition;
    }
}