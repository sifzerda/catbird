using System.Windows;
using Catbird.Views;
using CommunityToolkit.Mvvm.Input;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private bool CanExportWav() => CanEditAudio && CanUseEditHistory() && HasAudio;

    [RelayCommand(CanExecute = nameof(CanExportWav))]
    private void ExportAudio() => ShowExport(false);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void ExportSelection() => ShowExport(true);

    private void ShowExport(bool selected)
    {
        if (!CanExportWav() || ActiveSession is not { } session || ActiveEditState is not { } state) return;
        var timeline = selected ? state.Timeline.Slice(GetEditingSelection()) : state.Timeline;
        if (timeline.IsEmpty) return;
        try
        {
            IsProjectBusy = true;
            var dialog = new WavExportWindow(session, timeline, selected) { Owner = Application.Current.MainWindow };
            if (dialog.ShowDialog() == true) StatusMessage = dialog.Summary;
        }
        catch (Exception ex)
        {
            global::Catbird.Views.CatbirdDialog.ShowMessage(ex.Message, "Catbird - Audio export", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { IsProjectBusy = false; }
    }
}
