using System.IO;
using Catbird.Models;
using Catbird.Services;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunSessionRefactorTests()
    {
        Run("Untitled numbering fills gaps across open and closed sessions", () =>
        {
            var storage = new SessionStorageService(Path.Combine(TestDirectory, Guid.NewGuid().ToString("N")));
            var manager = new SessionManager(storage);
            manager.Sessions.Add(storage.CreateSession("Untitled 1"));
            manager.ClosedSessions.Add(storage.CreateSession("Untitled 2"));
            manager.ClosedSessions.Add(storage.CreateSession("Untitled 4"));
            Check(manager.CreateSession().Name == "Untitled 3", "Gap not reused");
            Check(manager.CreateSession().Name == "Untitled 5", "Existing name reused");
        });
        Run("Session size display retains unit boundaries and precision", () =>
        {
            Check(StorageSize.Format(1023) == "1023 B", "Bytes");
            Check(StorageSize.Format(1024) == $"{1d:N2} KiB", "KiB");
            Check(StorageSize.Format(1L << 20) == $"{1d:N2} MiB", "MiB");
            Check(StorageSize.Format(1L << 30) == $"{1d:N2} GiB", "GiB");
            Check(StorageSize.Format(1L << 40) == $"{1d:N2} TiB", "TiB");
            Check(StorageSize.Format(1L << 40, false) == $"{1024d:N2} GiB", "Session format");
        });
    }
}
