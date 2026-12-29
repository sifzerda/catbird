namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunLayoutTests()
    {
        Run("Device toolbar wraps below the breakpoint", () =>
        {
            Check(LayoutRules.StackDevices(1119.5) && !LayoutRules.StackDevices(1120), "Breakpoint");
        });
        Run("Toolbar scaling restores full size and stays bounded", () =>
        {
            Check(LayoutRules.Scale(860, 1100) == 860d / 1100, "Compact size");
            Check(LayoutRules.Scale(0, 1100) == 0.75 && LayoutRules.Scale(1400, 1100) == 1, "Bounds");
        });
        Run("Window size respects usable desktop and minimum", () =>
        {
            Check(LayoutRules.InitialExtent(850, 720, 560) == 704, "Taskbar allowance");
            Check(LayoutRules.InitialExtent(1400, 1920, 860) == 1400, "Wide screen");
            Check(LayoutRules.InitialExtent(850, 500, 560) == 560, "Minimum");
        });
    }
}
