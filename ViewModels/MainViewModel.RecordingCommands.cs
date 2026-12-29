namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private void RefreshRecordingCommands()
    {
        StopCommand.NotifyCanExecuteChanged();
        PauseRecordingCommand.NotifyCanExecuteChanged();
        RefreshTransportCommands();
    }
}
