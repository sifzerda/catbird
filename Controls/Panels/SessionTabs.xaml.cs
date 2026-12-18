using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Catbird.Models;
using Catbird.ViewModels;

namespace Catbird.Controls.Panels;

public partial class SessionTabs : UserControl
{
    private MainViewModel? viewModel;

    public SessionTabs()
    {
        InitializeComponent();

        Loaded += SessionTabs_Loaded;
        Unloaded += SessionTabs_Unloaded;
        DataContextChanged += SessionTabs_DataContextChanged;

    }

    private void SessionTabs_Loaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as MainViewModel);

        ScrollToActiveTab();
    }

    private void SessionTabs_Unloaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(null);
    }

    private void SessionTabs_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
            AttachViewModel(e.NewValue as MainViewModel);
    }

    private void AttachViewModel(MainViewModel? nextViewModel)
    {
        if (viewModel == nextViewModel)
            return;

        if (viewModel != null)
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;

        viewModel = nextViewModel;

        if (viewModel != null)
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveSession))
            ScrollToActiveTab();
    }

    private void ScrollToActiveTab()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (viewModel?.ActiveSession == null)
                return;

            var container = SessionItems.ItemContainerGenerator
                .ContainerFromItem(viewModel.ActiveSession) as FrameworkElement;

            container?.BringIntoView();

        }, DispatcherPriority.Loaded);
    }

    private void TabScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TabScrollViewer.ScrollableWidth <= 0)
            return;

        double offset = TabScrollViewer.HorizontalOffset - e.Delta;

        TabScrollViewer.ScrollToHorizontalOffset(offset);

        e.Handled = true;
    }

    private void SessionTab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: RecordingSession session })
            return;

        if (viewModel == null)
            return;

        // Middle-click closes the selected tab

        if (e.ChangedButton == MouseButton.Middle)
        {
            viewModel.CloseSessionCommand.Execute(session);

            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left)
            return;

        // Double-click renames the recording

        if (e.ClickCount == 2)
        {
            viewModel.RenameSessionCommand.Execute(session);

            e.Handled = true;
            return;
        }

        // Single-click switches recordings

        viewModel.SwitchSessionCommand.Execute(session);

        e.Handled = true;
    }
}