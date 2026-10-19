using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Lazy Mails context for a captured operator/image; owns one finite subscription session.</summary>
public sealed class MailHistoryViewModel : OwnedFeatureViewModel
{
    private readonly MailConversationSession session;
    private readonly int imageId;
    private readonly IMailAttachmentPublisher? publisher;
    private readonly Func<MailResponseContext, CancellationToken, Task>? respond;
    private readonly SynchronizationContext? context;
    private MailConversation? selected;
    private bool closed;
    private int invalidationPosted;
    /// <summary>Captures the presentation dispatcher; the session owns network work, this owner only publishes view state.</summary>
    public MailHistoryViewModel(MailConversationSession session, int imageId, IMailAttachmentPublisher? publisher = null,
        Func<MailResponseContext, CancellationToken, Task>? respond = null)
    {
        this.session = session; this.imageId = imageId; context = SynchronizationContext.Current;
        this.publisher = publisher;
        this.respond = respond;
        session.Invalidated += Invalidate;
    }
    /// <summary>Subscription changes require an explicit bounded reload, not a whole-mailbox background fetch.</summary>
    public bool IsStale { get; private set; }
    /// <summary>Current conversation page; constructing the view does not fetch history or message attachments.</summary>
    public MailConversationPage? Page { get; private set; }
    /// <summary>Captured summary selection, independent of later list refreshes.</summary>
    public MailConversation? Selected
    {
        get => selected;
        set { if (selected == value) return; selected = value; Cancel(); Message = null; Changed(); }
    }
    /// <summary>One lazily loaded message; attachment bodies remain unrequested.</summary>
    public MailMessage? Message { get; private set; }
    /// <summary>A configured owner may create an authorized response composer; this never sends automatically.</summary>
    public bool CanRespond => respond is not null && !IsBusy && Selected is not null;
    /// <summary>Rechecks current membership/body metadata and captures the native response source before opening a composer.</summary>
    public Task RespondAsync(bool forward)
    {
        var capture = Selected;
        if (respond is null || capture is null || Page?.Items.Contains(capture) != true) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var message = await session.ReadMessageAsync(imageId, capture, token);
            token.ThrowIfCancellationRequested();
            if (Selected != capture || message.ChangeKey is null) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            if (!forward && message.ReplyTo.IsDefault) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var replyTo = message.ReplyTo.IsDefault ? System.Collections.Immutable.ImmutableArray<MailRecipient>.Empty : message.ReplyTo;
            if (!forward && replyTo.IsEmpty && message.Sender is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var context = new MailResponseContext(imageId, capture, message.ChangeKey, forward, message.Attachments, message.Sender, replyTo);
            if (!context.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await respond(context, token);
        });
    }
    /// <summary>Explicit lazy load, including an opaque continuation; no full mailbox preload.</summary>
    public Task LoadAsync(string? continuation = null) => RunAsync(async token =>
    { var page = await session.ReadAsync(imageId, continuation, token); token.ThrowIfCancellationRequested(); selected = null; Message = null; Page = page; IsStale = false; Status = "Переписка: " + page.Items.Length + "."; });
    /// <summary>Loads only the selected captured message and checks that the selection came from the current authorized page.</summary>
    public Task OpenAsync()
    {
        var selected = Selected;
        if (selected is null || Page?.Items.Contains(selected) != true) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var message = await session.ReadMessageAsync(imageId, selected, token); token.ThrowIfCancellationRequested();
            if (Selected != selected) return; Message = message; Status = "Письмо загружено.";
        });
    }
    /// <summary>Explicit subscription reconnect, draining its previous owner rather than adding another connection.</summary>
    public Task ReconnectAsync() => RunAsync(async token => { await session.ReconnectAsync(token); Status = "Обновление переписки подключено."; });
    /// <summary>Saves only a selected message attachment; the publisher owns private staging and no-overwrite publication.</summary>
    public Task SaveAttachmentAsync(string attachmentId, string destination)
    {
        var capture = Selected;
        if (publisher is null || capture is null || Message?.Attachments.Any(x => x.Id == attachmentId) != true)
            return Task.CompletedTask;
        return RunAsync(async token =>
        {
            await publisher.PublishAsync(destination,
                (stream, cancellation) => session.CopyAttachmentAsync(imageId, capture, attachmentId, stream, cancellation), token);
            Status = "Вложение сохранено.";
        });
    }
    /// <summary>Drains pending history I/O then closes the subscription/callback owner.</summary>
    public override async ValueTask DisposeAsync()
    { closed = true; session.Invalidated -= Invalidate; await base.DisposeAsync(); await session.DisposeAsync(); }

    private void Invalidate()
    {
        if (Interlocked.Exchange(ref invalidationPosted, 1) != 0) return;
        void Publish(object? unused)
        {
            Interlocked.Exchange(ref invalidationPosted, 0);
            if (closed) return;
            IsStale = true;
            Status = session.SubscriptionIssue == DeliveryIssue.None ? "Переписка изменилась. Обновите список." : "Подписка прервана. Повторите подключение.";
            Changed();
        }
        if (context is null) Publish(null); else context.Post(Publish, null);
    }
}
