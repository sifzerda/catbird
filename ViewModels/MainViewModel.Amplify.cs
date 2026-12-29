using System.Windows;
using Catbird.Models.Editing;
using Catbird.Services.Audio.Editing;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    [RelayCommand(CanExecute = nameof(CanEditAudio))]
    private void Amplify() => ShowGainDialog(false);

    [RelayCommand(CanExecute = nameof(CanEditAudio))]
    private void Normalise() => ShowGainDialog(true);

    private void ShowGainDialog(bool normalise)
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
                token => audioAnalysisService.AnalyseTimelineAsync(session, region, token), normalise)
            {
                Owner = Application.Current.MainWindow
            };
            if (dialog.ShowDialog() != true || !CanEditAudio || ActiveSession != session ||
                ActiveEditState != state || !ReferenceEquals(source, state.Timeline)) return;

            if (normalise)
                GainEdit.Normalise(state, selection, cursor, dialog.Peak, dialog.TargetDb);
            else
                GainEdit.Apply(state, selection, cursor, dialog.Peak, dialog.GainDb, dialog.AllowClipping);
            RestoreEditSnapshot(state);
        }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, normalise ? "Catbird - Normalise" : "Catbird - Amplify", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
