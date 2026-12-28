using System.Windows;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    [RelayCommand(CanExecute = nameof(CanEditAudio))]
    private void Amplify()
    {
        var state = ActiveEditState;
        var session = ActiveSession;
        if (!CanEditAudio || session == null || state == null || session.Id != state.SessionId) return;
        try
        {
            var source = state.Timeline;
            var selection = GetEditingSelection();
            long cursor = GetEditingCursorFrame();
            var region = selection.IsEmpty ? source : source.Slice(selection);
            var dialog = new AmplifyWindow(region.Duration, selection.IsEmpty,
                token => audioAnalysisService.AnalyseTimelineAsync(session, region, token))
            {
                Owner = Application.Current.MainWindow
            };
            if (dialog.ShowDialog() != true || !CanEditAudio || ActiveSession != session ||
                ActiveEditState != state || !ReferenceEquals(source, state.Timeline)) return;

            GainEdit.Apply(state, selection, cursor, dialog.Peak, dialog.GainDb, dialog.AllowClipping);
            RestoreEditSnapshot(state);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Catbird - Amplify", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
