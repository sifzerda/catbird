using Catbird.Controls.Workspace;
using Catbird.Models;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunViewportColumnTests()
    {
        Run("Cursor redraw reuses peaks until invalidation", () =>
        {
            float[] samples = [0, -1, .5f, .25f];
            var view = new WaveformViewport(samples, samples, 0, 4, 48000, 1);
            var cache = new ViewportColumns();
            Check(cache.Update(view, samples, 1, 0, .25), "Initial build");
            Check(!cache.Update(view, samples, 1, 0, .25), "Unexpected rebuild");
            Check(cache[0] == (-1f, .5f, true), "Raw bounds");
            cache.Invalidate();
            Check(cache.Update(view, samples, 1, 0, .25), "Invalidation");
            Check(cache.Update(view, samples.ToArray(), 1, 0, .25), "Changed source");
        });
        Run("Viewport scroll, zoom and width changes retain edge peaks", () =>
        {
            float[] pairs = [-.5f, .25f, -.25f, .75f];
            var view = new WaveformViewport(pairs, pairs, 100, 108, 48000, 4);
            var cache = new ViewportColumns();
            cache.Update(view, pairs, 4, 96, .25);
            Check(!cache[0].Present && !cache[3].Present, "Empty margins");
            Check(cache[1] == (-.5f, .25f, true) && cache[2] == (-.25f, .75f, true), "Peak pairs");
            Check(cache.Update(view, pairs, 4, 102, .25) && cache[0] == (-.5f, .75f, true), "Fractional scroll");
            Check(cache.Update(view, pairs, 4, 102, .5) && cache[0].High == .25f, "Zoom");
            Check(cache.Update(view, pairs, 2, 102, .5) && cache[1].High == .75f, "Resize");
        });
    }
}
