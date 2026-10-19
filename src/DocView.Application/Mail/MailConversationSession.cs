using DocView.Domain;

namespace DocView.Application;

/// <summary>Owned EWS subscription; closes/drains callbacks without account mutation or hidden sends.</summary>
public interface IMailConversationSubscription : IAsyncDisposable
{
    /// <summary>Observed terminal stream/unsubscribe failure; no provider text or automatic send retry.</summary>
    DeliveryIssue Failure => DeliveryIssue.None;
}

/// <summary>Lazy current-operator Mails history and subscriptions; no arbitrary mailbox URL is accepted.</summary>
public interface IMailConversationSource
{
    /// <summary>Reads at most 100 summaries for the authorized operator and captured image.</summary>
    ValueTask<MailConversationPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token);
    /// <summary>Reads one authorized message on demand, with metadata only for its attachments.</summary>
    /// <remarks>The source must recheck operator/image membership and mailbox authorization, including opaque
    /// ItemId/ConversationId scope. Default refusal keeps older/unconfigured capabilities visibly unavailable.</remarks>
    ValueTask<MailMessage> ReadMessageAsync(int actorId, int imageId, MailConversation selection, CancellationToken token)
        => ValueTask.FromException<MailMessage>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Checks current conversation membership and streams a requested attachment to private caller-owned staging.</summary>
    ValueTask<long> CopyAttachmentAsync(int actorId, int imageId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token) => ValueTask.FromException<long>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Creates one owned subscription; callbacks only invalidate reads and must be short/observed.</summary>
    ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token);
}

/// <summary>Finite lazy history session with explicit subscription reconnect and bounded event deduplication.</summary>
public sealed class MailConversationSession(IMailConversationSource source, int actorId) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1); // Serializes subscription replacement and shutdown.
    private readonly object eventsSync = new(); // Protects callback event IDs; handlers execute outside the lock.
    private readonly HashSet<string> events = new(StringComparer.Ordinal);
    private readonly Queue<string> order = new();
    private IMailConversationSubscription? subscription;
    private bool closed;
    /// <summary>Safe invalidation; UI owns dispatch to its presentation context and coalesces reloads.</summary>
    public event Action? Invalidated;
    /// <summary>Observed native subscription health, including cleanup refusal; reconnect remains an explicit action.</summary>
    public DeliveryIssue SubscriptionIssue => subscription?.Failure ?? DeliveryIssue.None;

    /// <summary>Loads one bounded page on demand; caller selection changes cancel stale requests.</summary>
    public async ValueTask<MailConversationPage> ReadAsync(int imageId, string? continuation, CancellationToken token)
    {
        if (closed || actorId <= 0 || imageId <= 0 || continuation?.Length > 2048) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(20));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        var page = await source.ReadAsync(actorId, imageId, continuation, deadline.Token).ConfigureAwait(false);
        if (page is null || page.Items.IsDefault || page.Items.Length > 100 || page.Continuation?.Length > 2048 ||
            page.Items.Any(x => x is null || string.IsNullOrWhiteSpace(x.ItemId) || string.IsNullOrWhiteSpace(x.ConversationId)))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <summary>Explicit reconnect drains the previous subscription before installing one replacement.</summary>
    public async Task ReconnectAsync(CancellationToken token)
    {
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(20));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            if (closed || actorId <= 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (subscription is not null) { await subscription.DisposeAsync().ConfigureAwait(false); subscription = null; }
            subscription = await source.SubscribeAsync(actorId, OnEvent, deadline.Token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    /// <summary>Loads exactly the captured summary without preloading other conversation bodies or attachment bytes.</summary>
    public async ValueTask<MailMessage> ReadMessageAsync(int imageId, MailConversation selection, CancellationToken token)
    {
        if (closed || actorId <= 0 || imageId <= 0 || selection is null ||
            selection.ItemId is not { Length: > 0 and <= 2048 } || selection.ConversationId is not { Length: > 0 and <= 2048 })
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(20));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        var value = await source.ReadMessageAsync(actorId, imageId, selection, deadline.Token).ConfigureAwait(false);
        if (value is null || value.ItemId != selection.ItemId || value.ConversationId != selection.ConversationId ||
            value.Subject is not { Length: <= 998 } || value.HtmlBody is not { Length: <= 2097152 } ||
            value.Attachments.IsDefault || value.Attachments.Length > 100 ||
            value.Attachments.Any(x => x is null || x.Id is not { Length: > 0 and <= 2048 } || x.Name is not { Length: <= 512 } || x.Length is < 0 or > 104857600) ||
            value.Attachments.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != value.Attachments.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return value;
    }

    /// <summary>Downloads one explicitly selected attachment with fresh image membership and bounded metadata.</summary>
    public async ValueTask<long> CopyAttachmentAsync(int imageId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token)
    {
        var message = await ReadMessageAsync(imageId, selection, token).ConfigureAwait(false);
        var attachment = message.Attachments.SingleOrDefault(x => x.Id == attachmentId)
            ?? throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(60));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        long length = await source.CopyAttachmentAsync(actorId, imageId, selection, attachment.Id, destination, deadline.Token).ConfigureAwait(false);
        // Bound decoded content independently; the publisher verifies the actual copied byte count before publication.
        if (length is < 0 or > 104857600) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        deadline.Token.ThrowIfCancellationRequested();
        return length;
    }

    private void OnEvent(MailConversationEvent value)
    {
        if (value is null || value.EventId is not { Length: > 0 and <= 2048 } || value.ConversationId is not { Length: > 0 and <= 2048 }) return;
        lock (eventsSync)
        {
            if (closed || !events.Add(value.EventId)) return;
            order.Enqueue(value.EventId);
            if (order.Count > 256) events.Remove(order.Dequeue());
        }
        try { Invalidated?.Invoke(); } catch { /* Observer failure cannot repeat EWS or database effects. */ }
    }

    /// <summary>Closes the single subscription and awaits callback ownership release.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (eventsSync) closed = true;
            if (subscription is not null) { await subscription.DisposeAsync().ConfigureAwait(false); subscription = null; }
            Invalidated = null;
        }
        finally { gate.Release(); }
    }
}
