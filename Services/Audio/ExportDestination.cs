using System.IO;
using Catbird.Models;

namespace Catbird.Services.Audio;

internal static class ExportDestination
{
    internal static string Resolve(RecordingSession session, string destination, string extension)
    {
        string target = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(target), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose a filename ending in {extension}.");
        string folder = Path.GetFullPath(session.SessionDirectory);
        if (!Path.EndsInDirectorySeparator(folder)) folder += Path.DirectorySeparatorChar;
        if (target.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a folder outside Catbird session storage.");
        return target;
    }

    internal static string Prepare(string target, bool overwrite, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!overwrite && File.Exists(target)) throw new IOException("Destination already exists.");
        return Path.Combine(Path.GetDirectoryName(target)!, $".catbird-{Guid.NewGuid():N}.tmp");
    }

    internal static void Publish(string temp, string target, bool overwrite, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Move(temp, target, overwrite);
    }
}
