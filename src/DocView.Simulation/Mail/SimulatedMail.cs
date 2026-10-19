using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Explicit synthetic mail preparation; performs no LogEmail/Download writes or account changes.</summary>
public sealed class SimulatedMailPreparation : IMailPreparation
{
    private readonly ImmutableArray<OutputItemFacts> facts;
    private readonly ImmutableArray<byte> attachment;
    /// <summary>Transforms actual captured simulator facts for revocation/source-change scenarios only.</summary>
    public Func<OutputItemFacts, OutputItemFacts>? CurrentFacts { get; set; }
    /// <summary>Counts retained source holds; zero after completion proves simulator lease cleanup only.</summary>
    public int Held { get; private set; }
    /// <summary>Creates a bounded independent fixture from supplied synthetic bytes and exact capture facts.</summary>
    public SimulatedMailPreparation(ImmutableArray<OutputItemFacts> facts, ImmutableArray<byte> attachment)
    {
        if (facts.IsDefault || attachment.IsDefaultOrEmpty || attachment.Length > 1024 * 1024) throw new ArgumentException("Bounded synthetic fixtures are required.");
        this.facts = facts; this.attachment = attachment;
    }
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(OutputFactsReadResult.Completed(CurrentFacts is null ? facts : facts.Select(CurrentFacts).ToImmutableArray())); }
    /// <inheritdoc />
    public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request.Plan.Items.Length > 100) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        var rows = request.Plan.Items.Select(x => new MailAttachmentRead(x.ReviewedFacts.ItemId,
            new MemoryStream(attachment.ToArray(), writable: false), attachment.Length, "application/pdf")).ToImmutableArray();
        Held++; return ValueTask.FromResult<IPreparedMail>(new Prepared(request, rows, () => Held--));
    }
    private sealed class Prepared(MailPreparationRequest request, ImmutableArray<MailAttachmentRead> attachments, Action released) : IPreparedMail
    {
        private bool closed;
        public MailPreparationRequest Preparation => request;
        public ImmutableArray<MailAttachmentRead> Attachments => attachments;
        public async ValueTask ReleaseAsync(CancellationToken token)
        {
            if (closed) return;
            foreach (var row in attachments) { token.ThrowIfCancellationRequested(); await row.Content.DisposeAsync().ConfigureAwait(false); }
            closed = true; released();
        }
    }
}
/// <summary>Fake EWS counterpart; consumes borrowed attachments before returning, never sends to an address.</summary>
public sealed class SimulatedMailTransport(SimulatedDeliveryEndpoint endpoint) : IMailTransport
{
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token)
    {
        foreach (var attachment in preparation.Attachments)
        {
            long read = 0; byte[] buffer = new byte[65536]; int size;
            while ((size = await attachment.Content.ReadAsync(buffer, token).ConfigureAwait(false)) != 0) read += size;
            if (read != attachment.Length) return new(preparation.Preparation.Draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
        }
        return await endpoint.SubmitAsync(preparation.Preparation.Draft.IntentId, token).ConfigureAwait(false);
    }
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => endpoint.ReconcileAsync(intentId, token);
}
/// <summary>Lazy deterministic Mails history with an owned replacement subscription; no EWS connection.</summary>
public sealed class SimulatedMailConversations : IMailConversationSource
{
    private Action<MailConversationEvent>? callback;
    /// <summary>Observed lazy reads; constructing/connecting the session does not preload history.</summary>
    public int Reads { get; private set; }
    /// <summary>Observed separate lazy message reads; history summaries do not increment it.</summary>
    public int MessageReads { get; private set; }
    /// <inheritdoc />
    public ValueTask<MailMessage> ReadMessageAsync(int actorId, int imageId, MailConversation selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (actorId != 7 || imageId <= 0 || selection.ItemId != "SIM-ITEM" || selection.ConversationId != "SIM-CONVERSATION")
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        MessageReads++; return ValueTask.FromResult(new MailMessage(selection.ConversationId, selection.ItemId, "Synthetic conversation",
            "<p>Synthetic lazy message</p>", [new("SIM-ATTACHMENT", "Synthetic attachment.pdf", 128)]));
    }
    /// <summary>Live subscription ownership, bounded to one per simulator source.</summary>
    public int Subscriptions { get; private set; }
    /// <inheritdoc />
    public ValueTask<MailConversationPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token)
    { token.ThrowIfCancellationRequested(); Reads++; return ValueTask.FromResult(new MailConversationPage([new("SIM-CONVERSATION", "SIM-ITEM", "Synthetic conversation", DateTimeOffset.UnixEpoch)], null)); }
    /// <inheritdoc />
    public ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); if (Subscriptions != 0) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        callback = invalidate; Subscriptions++;
        return ValueTask.FromResult<IMailConversationSubscription>(new Subscription(() => { callback = null; Subscriptions--; }));
    }
    /// <summary>Emits one deterministic notification to the currently owned subscription.</summary>
    public void Emit(MailConversationEvent value) => callback?.Invoke(value);
    private sealed class Subscription(Action release) : IMailConversationSubscription
    { private bool closed; public ValueTask DisposeAsync() { if (!closed) { closed = true; release(); } return ValueTask.CompletedTask; } }
}
