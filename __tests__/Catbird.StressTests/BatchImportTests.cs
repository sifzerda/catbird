using System.IO;
using Catbird.Services.Audio;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunBatchImportTests()
    {
        Run("Batch continues after invalid and unsupported files", () =>
        {
            var batch = new AudioImportBatch();
            var order = new List<int>();
            batch.RunAsync(["a.WAV", "ignore.txt", "bad.mp3", "b.flac"], (file, index) =>
            {
                order.Add(index);
                if (file == "bad.mp3") throw new InvalidDataException("Broken audio");
                return Task.CompletedTask;
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(order.SequenceEqual(new[] { 1, 3, 4 }), "Wrong decode order.");
            Check(batch.Completed == 2 && batch.Failed == 2 && batch.Errors.Count == 2, "Incorrect totals.");
        });
        Run("Cancelling a queue retains completed imports", () =>
        {
            using var cancel = new CancellationTokenSource();
            var batch = new AudioImportBatch();
            int calls = 0;
            try
            {
                batch.RunAsync(["a.wav", "b.wav", "c.wav"], (_, index) =>
                {
                    calls++;
                    if (index == 2) cancel.Cancel();
                    cancel.Token.ThrowIfCancellationRequested();
                    return Task.CompletedTask;
                }, cancel.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Check(calls == 2 && batch.Completed == 1 && batch.Failed == 0, "Cancellation lost a result or continued.");
                return;
            }
            throw new Exception("Batch ignored cancellation.");
        });
    }
}
