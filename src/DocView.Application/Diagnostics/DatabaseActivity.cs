namespace DocView.Application;

/// <summary>Content-free scope transition, correlating entry acknowledgement with its exact release.</summary>
public sealed record DatabaseActivityChange(Guid ScopeId, long Version, bool Entering, int ActiveCount);

/// <summary>Process-local database activity ownership, independent of SQL providers and presentation frameworks.</summary>
public static class DatabaseActivity
{
    private static readonly object sync = new();
    private static readonly List<Func<bool, Task>> observers = [];
    private static readonly List<Func<DatabaseActivityChange, Task>> detailedObservers = [];
    private static int count;
    private static long version;
    /// <summary>Includes connection opening, result consumption and resource disposal, not only command execution.</summary>
    public static int ActiveCount => Volatile.Read(ref count);
    /// <summary>Presentation awaits entry acknowledgement before database work starts. Observer failures never alter SQL effects.</summary>
    public static async Task<IDisposable> EnterAsync()
    {
        Guid id = Guid.NewGuid(); DatabaseActivityChange change;
        lock (sync) { count++; change = new(id, ++version, true, count); }
        await PublishAsync(change).ConfigureAwait(false);
        return new Lease(id);
    }
    /// <summary>Registers a process-local presentation observer; removal does not cancel database work.</summary>
    public static IDisposable Observe(Func<bool, Task> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (sync) observers.Add(observer);
        return new Subscription(observer);
    }
    /// <summary>Additive identity/count observer; entry remains acknowledged before SQL dispatch.</summary>
    public static IDisposable ObserveChanges(Func<DatabaseActivityChange, Task> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (sync) detailedObservers.Add(observer);
        return new DetailedSubscription(observer);
    }
    private static async Task PublishAsync(DatabaseActivityChange change)
    {
        Func<bool, Task>[] snapshot; Func<DatabaseActivityChange, Task>[] detailed;
        lock (sync) { snapshot = observers.ToArray(); detailed = detailedObservers.ToArray(); }
        foreach (var observer in snapshot)
            try { await observer(change.Entering).ConfigureAwait(false); } catch { /* UI observation must not change dispatch or effects. */ }
        foreach (var observer in detailed)
            try { await observer(change).ConfigureAwait(false); } catch { /* Diagnostics never change SQL effects. */ }
    }
    private sealed class Lease(Guid id) : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            DatabaseActivityChange change;
            lock (sync) { count--; change = new(id, ++version, false, count); }
            _ = PublishAsync(change);
        }
    }
    private sealed class Subscription(Func<bool, Task> observer) : IDisposable
    {
        public void Dispose() { lock (sync) observers.Remove(observer); }
    }
    private sealed class DetailedSubscription(Func<DatabaseActivityChange, Task> observer) : IDisposable
    {
        public void Dispose() { lock (sync) detailedObservers.Remove(observer); }
    }
}
