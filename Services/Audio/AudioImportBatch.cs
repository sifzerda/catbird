using System.IO;

namespace Catbird.Services.Audio;

public sealed class AudioImportBatch
{
    private static readonly HashSet<string> Extensions = new(
        AudioImportService.Patterns.Split(';').Select(pattern => pattern[1..]), StringComparer.OrdinalIgnoreCase);

    public static bool Supports(string path) => Extensions.Contains(Path.GetExtension(path));

    public int Completed { get; private set; }
    public int Failed { get; private set; }
    public List<string> Errors { get; } = new();

    public async Task RunAsync(string[] paths, Func<string, int, Task> import, CancellationToken token)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!Supports(paths[i])) throw new NotSupportedException("Unsupported audio type.");
                await import(paths[i], i + 1);
                Completed++;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                Failed++;
                if (Errors.Count < 6) Errors.Add($"{Path.GetFileName(paths[i])} — {ex.Message}");
            }
        }
    }
}
