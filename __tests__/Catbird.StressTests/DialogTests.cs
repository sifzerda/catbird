using System.Windows;
using Catbird.Views;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunDialogTests()
    {
        Run("Dialog dismissal never confirms a destructive action", () =>
        {
            Check(CatbirdDialog.Dismissal(MessageBoxButton.YesNo) == MessageBoxResult.No, "Unsafe default");
            Check(CatbirdDialog.Dismissal(MessageBoxButton.OK) == MessageBoxResult.OK, "Unexpected acknowledgement");
        });
        Run("Dialog captions retain context", () =>
        {
            Check(CatbirdDialog.HeadingFor("Catbird - Recording Error") == "Recording Error", "Prefix not removed");
            Check(CatbirdDialog.HeadingFor("About Catbird") == "About Catbird", "Unexpected title change");
        });
    }
}
