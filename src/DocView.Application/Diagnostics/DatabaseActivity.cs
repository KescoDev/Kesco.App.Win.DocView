namespace DocView.Application;

/// <summary>Process-local database activity ownership, independent of SQL providers and presentation frameworks.</summary>
public static class DatabaseActivity
{
    private static readonly object sync = new();
    private static readonly List<Func<bool, Task>> observers = [];
    private static int count;
    /// <summary>Includes connection opening, result consumption and resource disposal, not only command execution.</summary>
    public static int ActiveCount => Volatile.Read(ref count);
    /// <summary>Presentation awaits entry acknowledgement before database work starts. Observer failures never alter SQL effects.</summary>
    public static async Task<IDisposable> EnterAsync()
    {
        Interlocked.Increment(ref count);
        await PublishAsync(true).ConfigureAwait(false);
        return new Lease();
    }
    /// <summary>Registers a process-local presentation observer; removal does not cancel database work.</summary>
    public static IDisposable Observe(Func<bool, Task> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (sync) observers.Add(observer);
        return new Subscription(observer);
    }
    private static async Task PublishAsync(bool entering)
    {
        Func<bool, Task>[] snapshot; lock (sync) snapshot = observers.ToArray();
        foreach (var observer in snapshot)
            try { await observer(entering).ConfigureAwait(false); } catch { /* UI observation must not change dispatch or effects. */ }
    }
    private sealed class Lease : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            Interlocked.Decrement(ref count);
            _ = PublishAsync(false);
        }
    }
    private sealed class Subscription(Func<bool, Task> observer) : IDisposable
    {
        public void Dispose() { lock (sync) observers.Remove(observer); }
    }
}
