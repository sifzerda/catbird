namespace Catbird;

public static class LayoutRules
{
    public static bool StackDevices(double width) => width < 1120;

    public static double Scale(double width, double target) =>
        Math.Clamp(width / target, 0.75, 1.0);

    public static double InitialExtent(double preferred, double available, double minimum) =>
        available > 0 ? Math.Clamp(available - 16, minimum, preferred) : preferred;
}
