using System.Threading.Channels;

namespace DocView.Application;

/// <summary>Monotonic shared view state; coalescing snapshots never coalesces accepted editing operations.</summary>
/// <remarks>Version is local publication ordering, not a database revision or save receipt. IsClosed invalidates
/// borrowed pixels immediately; a dirty graph may remain in this final state after an explicit discard.</remarks>
public sealed record DocumentEditingChange(long Version, DocumentEditingViewSnapshot State, bool IsClosed);

/// <summary>One borrowed editor-view subscription, owning only its bounded channel registration.</summary>
/// <remarks>One consumer reads Changes on its presentation context and owns its task/cancellation. Capacity one,
/// latest snapshot wins; independent views share immutable metadata, never image buffers. Disposal unsubscribes
/// and ends this reader, without disposing the draft or another window. Session close completes all readers.</remarks>
public sealed class DocumentEditingSubscription : IAsyncDisposable
{
    private readonly DocumentEditingNotifications owner;
    internal Channel<DocumentEditingChange> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<DocumentEditingChange>(
        new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest, AllowSynchronousContinuations = false });
    internal DocumentEditingSubscription(DocumentEditingNotifications owner) => this.owner = owner;
    /// <summary>Current immutable publication, including close/freeze, before this view's asynchronous projection completes.</summary>
    /// <remarks>Used to reject stale display frames and borrowed preparation evidence; this grants neither database authority nor mutation access.
    /// A short metadata lock performs no IO, callbacks or provider work. Disposed views must also check their lease.</remarks>
    public DocumentEditingChange Current => owner.Current;
    /// <summary>Latest-state stream; caller owns/awaits its enumeration task and supplies view-lifetime cancellation.</summary>
    public IAsyncEnumerable<DocumentEditingChange> Changes(CancellationToken token) => Channel.Reader.ReadAllAsync(token);
    /// <summary>Idempotently detaches this view; no archive or editing artifact is touched.</summary>
    public ValueTask DisposeAsync() { owner.Remove(this); return ValueTask.CompletedTask; }
}

/// <summary>Session-owned publication hub; only the mutation consumer publishes immutable captured state.</summary>
/// <remarks>Registration/publication may overlap. A short lock protects version/latest/channel identity only;
/// no IO, UI callback or continuation executes inside it. At most sixteen registrations, no per-event tasks.</remarks>
internal sealed class DocumentEditingNotifications(DocumentEditingViewSnapshot initial)
{
    internal const int MaximumSubscriptions = 16;
    private readonly HashSet<DocumentEditingSubscription> subscribers = [];
    // Protects initial replay, monotonically ordered publication and completion against concurrent unsubscribe.
    private readonly object sync = new();
    private DocumentEditingChange latest = new(0, initial, false);
    private bool completed;
    /// <summary>Borrowed immutable metadata for fast display invalidation across delayed view-state consumers.</summary>
    internal DocumentEditingChange Current { get { lock (sync) return latest; } }
    internal DocumentEditingSubscription Subscribe()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(completed, this);
            if (subscribers.Count >= MaximumSubscriptions) throw new DocumentContentException("Достигнут предел окон для одного редактора.");
            var subscription = new DocumentEditingSubscription(this); subscribers.Add(subscription);
            subscription.Channel.Writer.TryWrite(latest); return subscription;
        }
    }
    internal EditingRequestResult Publish(EditingRequestResult result, bool closed)
    {
        if (result.State is null) return result;
        lock (sync)
        {
            if (completed) return result;
            latest = new(checked(latest.Version + 1), result.State, closed);
            foreach (var subscription in subscribers) subscription.Channel.Writer.TryWrite(latest);
            return result with { StateVersion = latest.Version };
        }
    }
    internal void Complete()
    {
        lock (sync)
        {
            if (completed) return; completed = true;
            latest = latest with { Version = checked(latest.Version + 1), IsClosed = true };
            foreach (var subscription in subscribers)
            { subscription.Channel.Writer.TryWrite(latest); subscription.Channel.Writer.TryComplete(); }
            subscribers.Clear();
        }
    }
    internal void Remove(DocumentEditingSubscription subscription)
    {
        lock (sync) { subscribers.Remove(subscription); subscription.Channel.Writer.TryComplete(); }
    }
}
