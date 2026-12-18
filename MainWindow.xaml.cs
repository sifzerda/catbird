using System.Windows;
using Carbon.ViewModels;

namespace Carbon;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        DataContext = new MainViewModel();
    }
}