namespace DocView.Application;

/// <summary>Finite non-database budget; actual SQL phases retain their independent command and connection timeouts.</summary>
/// <remarks>SQL admission suspends only registered automatic timers, never caller/lifetime cancellation.
/// Remaining non-SQL time resumes after resource cleanup. Ordinary codec/browser/IPC timers are unchanged.
/// This additive scope lets nested application budgets exclude the same SQL phase without changing database APIs.</remarks>
public sealed class DatabaseAwareDeadline : IDisposable
{
    /// <summary>Default SQL execution timeout, independent of connection establishment.</summary>
    public const int CommandTimeoutSeconds = 120;
    private static readonly AsyncLocal<DatabaseAwareDeadline?> Ambient = new();
    private readonly DatabaseAwareDeadline? parent;
    private readonly TimeProvider clock;
    private readonly object sync = new();
    private readonly CancellationTokenSource source = new();
    private readonly ITimer timer;
    private TimeSpan remaining;
    private long started;
    private int suspensions;
    private bool disposed, expired;
    /// <summary>Automatic non-SQL deadline token; caller tokens are linked independently by the owning operation.</summary>
    public CancellationToken Token => source.Token;
    /// <summary>True after the non-SQL budget expired.</summary>
    public bool IsCancellationRequested => source.IsCancellationRequested;
    /// <summary>Starts a bounded local budget. Queued owners can activate the captured context in their consumer.</summary>
    public DatabaseAwareDeadline(TimeSpan timeout, TimeProvider? timeProvider = null, bool activate = true)
    {
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMilliseconds(uint.MaxValue - 1d)) throw new ArgumentOutOfRangeException(nameof(timeout));
        clock = timeProvider ?? TimeProvider.System; parent = Ambient.Value; remaining = timeout; started = clock.GetTimestamp();
        timer = clock.CreateTimer(Expire, null, timeout, Timeout.InfiniteTimeSpan);
        if (activate) Ambient.Value = this;
    }
    private void Expire(object? _)
    {
        lock (sync) { if (disposed || expired || suspensions != 0) return; expired = true; }
        try { source.Cancel(); } catch (ObjectDisposedException) { } catch (AggregateException) { /* Cancellation still reaches every subscriber; observer failure cannot escape a timer thread. */ }
    }
    /// <summary>Activates a previously captured queue budget for this async flow and restores its predecessor on exit.</summary>
    public IDisposable Activate()
    { var previous = Ambient.Value; Ambient.Value = this; return new Restore(previous); }
    /// <summary>Called by the executor before SQL admission; all registered parent timers resume after actual SQL cleanup.</summary>
    public static IDisposable SuspendForDatabase()
    {
        var scopes = new List<DatabaseAwareDeadline>();
        for (var current = Ambient.Value; current is not null; current = current.parent)
        {
            lock (current.sync)
            {
                if (current.disposed || current.expired) continue;
                if (current.suspensions++ == 0)
                {
                    current.remaining -= current.clock.GetElapsedTime(current.started);
                    current.timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                }
                scopes.Add(current);
            }
        }
        return new Resume(scopes);
    }
    private void ResumeTimer()
    {
        bool cancel = false;
        lock (sync)
        {
            if (--suspensions != 0 || disposed || expired) return;
            if (remaining <= TimeSpan.Zero) { expired = true; cancel = true; }
            else { started = clock.GetTimestamp(); timer.Change(remaining, Timeout.InfiniteTimeSpan); }
        }
        if (cancel) try { source.Cancel(); } catch (ObjectDisposedException) { } catch (AggregateException) { }
    }
    /// <summary>Stops this timer; does not cancel the user's separate lifetime or any other operation.</summary>
    public void Dispose()
    {
        lock (sync) { if (disposed) return; disposed = true; timer.Dispose(); }
        if (ReferenceEquals(Ambient.Value, this)) Ambient.Value = parent;
        source.Dispose();
    }
    private sealed class Restore(DatabaseAwareDeadline? previous) : IDisposable
    { public void Dispose() => Ambient.Value = previous; }
    private sealed class Resume(List<DatabaseAwareDeadline> scopes) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) != 0) return; foreach (var scope in scopes) scope.ResumeTimer(); }
    }
}
