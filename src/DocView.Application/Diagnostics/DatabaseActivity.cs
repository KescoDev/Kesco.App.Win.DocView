namespace DocView.Application;

/// <summary>Content-free scope transition, correlating entry acknowledgement with its exact release.</summary>
public sealed record DatabaseActivityChange(Guid ScopeId, long Version, bool Entering, int ActiveCount)
{
    /// <summary>Optional UI panel identity captured at entry; absent for autonomous/background work.</summary>
    public Guid? PanelOwner { get; init; }
}

/// <summary>Process-local database activity ownership, independent of SQL providers and presentation frameworks.</summary>
public static class DatabaseActivity
{
    private static readonly object sync = new();
    private static readonly List<Func<bool, Task>> observers = [];
    private static readonly List<Func<DatabaseActivityChange, Task>> detailedObservers = [];
    private static int count;
    private static long version;
    private static readonly AsyncLocal<Guid?> panelOwner = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<string, Guid>> panelBindings = new();
    /// <summary>Current UI route; activity counters do not depend on a route being present.</summary>
    public static Guid? CurrentPanelOwner => panelOwner.Value;
    /// <summary>Routes nested asynchronous SQL through one explicit UI panel. Dispose restores the caller's route.</summary>
    public static IDisposable RoutePanel(Guid owner)
    {
        var previous = panelOwner.Value; panelOwner.Value = owner; return new RouteLease(previous);
    }
    /// <summary>Binds a producer object and operation role without introducing any presentation dependency.</summary>
    public static IDisposable BindPanel(object producer, string role, Guid owner)
    {
        ArgumentNullException.ThrowIfNull(producer); ArgumentException.ThrowIfNullOrEmpty(role);
        lock (sync) panelBindings.GetOrCreateValue(producer)[role] = owner;
        return new BindingLease(producer, role, owner);
    }
    /// <summary>Producer hook for content, thumbnail or signature operations; unmatched work has no UI route.</summary>
    public static IDisposable RoutePanel(object producer, string role)
    {
        Guid? owner = null;
        lock (sync) if (panelBindings.TryGetValue(producer, out var values) && values.TryGetValue(role, out var found)) owner = found;
        var previous = panelOwner.Value; panelOwner.Value = owner; return new RouteLease(previous);
    }
    /// <summary>Includes connection opening, result consumption and resource disposal, not only command execution.</summary>
    public static int ActiveCount => Volatile.Read(ref count);
    /// <summary>Presentation awaits entry acknowledgement before database work starts. Observer failures never alter SQL effects.</summary>
    public static async Task<IDisposable> EnterAsync()
    {
        Guid id = Guid.NewGuid(); DatabaseActivityChange change;
        Guid? owner = panelOwner.Value;
        lock (sync) { count++; change = new(id, ++version, true, count) { PanelOwner = owner }; }
        await PublishAsync(change).ConfigureAwait(false);
        return new Lease(id, owner);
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
    private sealed class Lease(Guid id, Guid? owner) : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            DatabaseActivityChange change;
            lock (sync) { count--; change = new(id, ++version, false, count) { PanelOwner = owner }; }
            _ = PublishAsync(change);
        }
    }
    private sealed class RouteLease(Guid? previous) : IDisposable
    {
        private bool disposed;
        public void Dispose() { if (disposed) return; disposed = true; panelOwner.Value = previous; }
    }
    private sealed class BindingLease(object producer, string role, Guid owner) : IDisposable
    {
        public void Dispose()
        {
            lock (sync) if (panelBindings.TryGetValue(producer, out var values) && values.TryGetValue(role, out var current) && current == owner) values.Remove(role);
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
