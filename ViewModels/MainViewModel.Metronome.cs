using System.Windows;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private MetronomeWindow? metronome;

    [RelayCommand]
    private void OpenMetronome()
    {
        if (metronome != null)
        {
            if (metronome.WindowState == WindowState.Minimized) metronome.WindowState = WindowState.Normal;
            metronome.Activate();
            return;
        }
        metronome = new MetronomeWindow { Owner = Application.Current.MainWindow };
        metronome.Closed += (_, _) => metronome = null;
        metronome.Show();
    }
}
