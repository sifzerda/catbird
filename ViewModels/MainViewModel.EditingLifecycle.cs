using System.ComponentModel;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private bool editingInitialised;

    // Connect editing to the application lifecycle

    private void InitialiseEditing()
    {
        if (editingInitialised)
            return;

        editManager.Warning = message => global::Catbird.Views.CatbirdDialog.ShowMessage(message,
            "Catbird - Editing history", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        editingInitialised = true;
        PropertyChanged += Editing_PropertyChanged;
        AudioChanged += Editing_AudioChanged;
        sessionManager.SessionDiscarded += Editing_SessionDiscarded;
        InitialiseSessionEditing();
    }

    // React to recording and session changes

    private void Editing_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ActiveSession):

                InitialiseSessionEditing();

                break;

            case nameof(SelectionStart):
            case nameof(SelectionEnd):
                RefreshClipboardCommands();
                break;

            case nameof(HasAudio):
                RefreshClipboardCommands();

                if (HasAudio && !IsRecording)
                    InitialiseSessionEditing();

                break;

            case nameof(IsRecording):

                if (IsRecording)
                    DetachSessionEditing();
                else
                    InitialiseSessionEditing();

                RefreshEditHistoryCommands();

                break;

            case nameof(IsPlaying):
            case nameof(IsPaused):
            case nameof(IsGeneratingTestAudio):
            case nameof(IsProjectBusy):

                OnPropertyChanged(nameof(CanEditAudio));

                RefreshEditHistoryCommands();

                break;
        }
    }

    // Initialise editing after waveform or recording updates

    private void Editing_AudioChanged(object? sender, EventArgs e)
    {
        if (!IsRecording)
            InitialiseSessionEditing();
    }

    // Permanently release editing history for discarded recordings

    private void Editing_SessionDiscarded(Guid sessionId)
    {
        if (ActiveEditState?.SessionId == sessionId)
            DetachSessionEditing();

        audioClipboard.Release(sessionId);
        editManager.Remove(sessionId);
        RefreshClipboardCommands();
    }

    // Release editing event subscriptions

    public void DisposeEditing()
    {
        if (!editingInitialised)
            return;

        PropertyChanged -= Editing_PropertyChanged;
        AudioChanged -= Editing_AudioChanged;
        sessionManager.SessionDiscarded -= Editing_SessionDiscarded;
        DetachSessionEditing();
        editingInitialised = false;
    }
}
