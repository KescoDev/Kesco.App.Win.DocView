using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Owns DIV-005 activation/recovery scheduling for one archive window.</summary>
/// <remarks>
/// UDP producers and the sole 60-second timer only enqueue hints. One NotificationQueue consumer
/// awaits the injected refresh; the WPF composition must marshal that delegate asynchronously.
/// Inactive/editor states cancel the current read and reconcile on activation. Busy navigation
/// retains one dirty requirement only when an actual event was deferred; its completion alone
/// does not trigger a refresh. An owned refresh must not suspend itself through its busy reports.
/// The timer requests a check every 60 seconds; ticks never perform I/O.
/// The timer exception is explicitly approved in DIV-005; no database layer changes are required.
/// All entry points are thread-safe. Dispose cancels and observes the queue before releasing tokens.
/// </remarks>
public sealed class NotificationCoordinator : IAsyncDisposable
{
    /// <summary>Approved control-check interval; tests advance an injected TimeProvider instead of shortening production time.</summary>
    public static readonly TimeSpan ReconciliationInterval = TimeSpan.FromSeconds(60);
    // Protects activation generations, token lifetime and publication/shutdown as one invariant.
    private readonly object gate = new();
    private readonly NotificationQueue queue;
    private readonly ITimer timer;
    private readonly Func<NotificationBatch, CancellationToken, Task> refresh;
    private CancellationTokenSource? phase;
    private bool enabled, stopped, refreshing, busy, dirty;
    private Task? disposal;

    /// <summary>Creates a disabled owner; the view enables it after initial loading and pauses it during editing.</summary>
    public NotificationCoordinator(Func<NotificationBatch, CancellationToken, Task> refresh,
        ILogger<NotificationQueue> logger, TimeProvider? clock = null)
    {
        this.refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));
        queue = new NotificationQueue(RefreshAsync, logger);
        timer = (clock ?? TimeProvider.System).CreateTimer(_ => RequestReconciliation(), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Enables only an active, ready window without a mutable child dialog; repeated state reports do nothing.</summary>
    public void SetEnabled(bool value)
    {
        lock (gate)
        {
            if (stopped || enabled == value) return;
            enabled = value;
            busy = false; dirty = false;
            if (value)
            {
                phase = new();
                queue.RequestReconciliation();
                timer.Change(ReconciliationInterval, ReconciliationInterval);
            }
            else
            {
                timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                phase!.Cancel(); phase.Dispose(); phase = null;
            }
        }
    }

    /// <summary>Separates activation/editor suspension from transient loading caused by this controller's own refresh.</summary>
    /// <remarks>Called by a View's state publication. An owned refresh may set its workspace busy;
    /// treating that as deactivation cancels itself and reactivation creates an endless reconciliation loop.
    /// Real deactivation or an editor still cancels the phase. Other navigation invalidates stale reads
    /// through its own request owner. A deferred event is coalesced into one reconciliation when
    /// ordinary loading finishes; no event means no extra read. No additional timer/consumer is added.</remarks>
    public void SetAvailability(bool active, bool busy)
    {
        lock (gate)
        {
            SetEnabled(active);
            if (!active || stopped || refreshing) return;
            this.busy = busy;
            if (!busy && dirty) { dirty = false; queue.RequestReconciliation(); }
        }
    }

    /// <summary>Publishes a parsed UDP hint; while disabled its effect is covered by the full refresh on resume.</summary>
    public bool Publish(DatabaseNotification hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        lock (gate)
        {
            if (stopped) return false;
            if (!enabled) return true;
            if (busy) { dirty = true; return true; }
            return queue.Publish(hint);
        }
    }

    /// <summary>Used by timer/manual/reconnect events; no work is started while the view is unavailable.</summary>
    public bool RequestReconciliation()
    {
        lock (gate)
        { if (stopped) return false; if (!enabled) return true; if (busy) { dirty = true; return true; } return queue.RequestReconciliation(); }
    }

    private async Task RefreshAsync(NotificationBatch batch, CancellationToken lifetime)
    {
        CancellationTokenSource linked;
        lock (gate)
        {
            if (!enabled || stopped) return;
            if (busy) { dirty = true; return; }
            linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime, phase!.Token);
            refreshing = true;
        }
        using (linked)
        {
            try { await refresh(batch, linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
            finally { lock (gate) refreshing = false; }
        }
    }

    /// <summary>Stops timer producers first, cancels and drains refresh work, then releases all cancellation sources.</summary>
    public ValueTask DisposeAsync() { lock (gate) return new(disposal ??= DisposeCoreAsync()); }
    private async Task DisposeCoreAsync()
    {
        stopped = true; enabled = false; phase?.Cancel();
        await timer.DisposeAsync().ConfigureAwait(false);
        await queue.DisposeAsync().ConfigureAwait(false);
        lock (gate)
        {
            phase?.Dispose(); phase = null;
        }
    }
}
