// ViewModels/MainViewModel.cs

using CommunityToolkit.Mvvm.ComponentModel;

namespace Fader.ViewModels;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string applicationTitle = "Fader";

    [ObservableProperty]
    private string statusMessage = "Ready";

    [ObservableProperty]
    private bool isRecording;

    [ObservableProperty]
    private bool isPlaying;

    [ObservableProperty]
    private bool isPaused;

    [ObservableProperty]
    private bool hasAudio;

    [ObservableProperty]
    private double volume = 1.0;

    [ObservableProperty]
    private TimeSpan duration = TimeSpan.Zero;

    [ObservableProperty]
    private TimeSpan currentPosition = TimeSpan.Zero;
}