using System.Windows;
using System.Windows.Controls;

namespace Catbird.Controls.Toolbars;

public partial class DeviceToolbar : UserControl
{
    public DeviceToolbar()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool stacked = LayoutRules.StackDevices(e.NewSize.Width);
            if (stacked == (Grid.GetRow(FormatChoices) == 1)) return;
            Grid.SetColumnSpan(DeviceChoices, stacked ? 2 : 1);
            Grid.SetRow(FormatChoices, stacked ? 1 : 0);
            Grid.SetColumn(FormatChoices, stacked ? 0 : 1);
            Grid.SetColumnSpan(FormatChoices, stacked ? 2 : 1);
            FormatChoices.Margin = stacked ? new Thickness(0, 6, 0, 0) : new Thickness(10, 0, 0, 0);
        };
    }
}