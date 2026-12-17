using System.Security.Cryptography;
using System.Text;

namespace PhoenixToolkit.Services;

// A process owns a target while its named event is open. A second activation signals that window.
internal sealed class PortableLease : IDisposable
{
    private readonly EventWaitHandle signal;
    private readonly RegisteredWaitHandle? listener;

    private PortableLease(EventWaitHandle signal, Action? activate)
    {
        this.signal = signal;
        if (activate != null)
            listener = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => activate(), null, Timeout.Infinite, false);
    }

    private static string Key(string path) => @"Global\PhoenixToolkit.Portable." +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));

    public static PortableLease? TryAcquire(string target, Action? activate = null)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, Key(target), out var owner);
        if (owner) return new(signal, activate);
        using (signal) if (activate != null) signal.Set();
        return null;
    }

    // Synchronous by design: mutex ownership is thread-affine. Never wait for a target inside this lock.
    public static void WithRoot(string root, Action action)
    {
        using var mutex = new Mutex(false, Key(root) + ".root");
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { /* Recovery checks the on-disk state under the acquired lock. */ }
        try { action(); }
        finally { mutex.ReleaseMutex(); }
    }

    public void Dispose()
    {
        listener?.Unregister(null);
        signal.Dispose();
    }
}
