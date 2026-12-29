using System.Threading;

namespace Catbird.Services;

// The named event is both the instance marker and the activation signal.
// AutoReset retains a signal received before the primary starts listening.
public sealed class LaunchGate : IDisposable
{
    private readonly EventWaitHandle signal;
    private RegisteredWaitHandle? registration;
    private int disposed;
    public bool IsPrimary { get; }

    public LaunchGate(string name)
    {
        signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool created);
        IsPrimary = created;
        if (!created) signal.Set();
    }

    public void Listen(Action activate)
    {
        ArgumentNullException.ThrowIfNull(activate);
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        if (!IsPrimary || registration != null)
            throw new InvalidOperationException("Only the primary instance can register one activation handler.");
        registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
        {
            if (Volatile.Read(ref disposed) == 0) activate();
        }, null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        registration?.Unregister(null);
        signal.Dispose();
    }
}
