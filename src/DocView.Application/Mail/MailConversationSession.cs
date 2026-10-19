using DocView.Domain;

namespace DocView.Application;

/// <summary>Управляемая подписка EWS; закрывает обработчики и дожидается их без изменения учётной записи и скрытых отправок.</summary>
public interface IMailConversationSubscription : IAsyncDisposable
{
    /// <summary>Наблюдаемая окончательная ошибка потока или снятия подписки; без текста поставщика и автоматического повторения отправки.</summary>
    DeliveryIssue Failure => DeliveryIssue.None;
}

/// <summary>Отложенная история Mails текущего оператора и подписки; произвольный URL почтового ящика не принимается.</summary>
public interface IMailConversationSource
{
    /// <summary>Читает не более 100 кратких записей для разрешённого оператора и зафиксированного изображения.</summary>
    ValueTask<MailConversationPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token);
    /// <summary>По требованию читает одно разрешённое сообщение и только метаданные его вложений.</summary>
    /// <remarks>The source must recheck operator/image membership and mailbox authorization, including opaque
    /// ItemId/ConversationId scope. Default refusal keeps older/unconfigured capabilities visibly unavailable.</remarks>
    ValueTask<MailMessage> ReadMessageAsync(int actorId, int imageId, MailConversation selection, CancellationToken token)
        => ValueTask.FromException<MailMessage>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Проверяет текущую принадлежность беседе и передаёт запрошенное вложение потоком в закрытое промежуточное хранение вызывающей стороны.</summary>
    ValueTask<long> CopyAttachmentAsync(int actorId, int imageId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token) => ValueTask.FromException<long>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Создаёт одну управляемую подписку; обработчики только аннулируют результаты чтения и должны быть короткими и наблюдаемыми.</summary>
    ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token);
}

/// <summary>Ограниченный сеанс отложенной истории с явным переподключением подписки и ограниченным устранением дубликатов событий.</summary>
public sealed class MailConversationSession(IMailConversationSource source, int actorId) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1); // Serializes subscription replacement and shutdown.
    private readonly object eventsSync = new(); // Protects callback event IDs; handlers execute outside the lock.
    private readonly HashSet<string> events = new(StringComparer.Ordinal);
    private readonly Queue<string> order = new();
    private IMailConversationSubscription? subscription;
    private bool closed;
    /// <summary>Безопасное уведомление об устаревании; интерфейс отвечает за передачу своему контексту и объединяет обновления.</summary>
    public event Action? Invalidated;
    /// <summary>Наблюдаемое состояние реальной подписки, включая отказ очистки; переподключение остаётся явным действием.</summary>
    public DeliveryIssue SubscriptionIssue => subscription?.Failure ?? DeliveryIssue.None;

    /// <summary>Загружает одну ограниченную страницу по требованию; смена выбора вызывающей стороны отменяет устаревшие запросы.</summary>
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

    /// <summary>Явное переподключение дожидается завершения предыдущей подписки до установки единственной замены.</summary>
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

    /// <summary>Загружает точно зафиксированную краткую запись без предварительного чтения тел других бесед и байтов вложений.</summary>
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

    /// <summary>Загружает одно явно выбранное вложение со свежей проверкой принадлежности изображению и ограниченными метаданными.</summary>
    public async ValueTask<long> CopyAttachmentAsync(int imageId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token)
    {
        var message = await ReadMessageAsync(imageId, selection, token).ConfigureAwait(false);
        var attachment = message.Attachments.SingleOrDefault(x => x.Id == attachmentId)
            ?? throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(60));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        long length = await source.CopyAttachmentAsync(actorId, imageId, selection, attachment.Id, destination, deadline.Token).ConfigureAwait(false);
        // Независимо ограничиваем декодированное содержимое; издатель проверяет фактически скопированное число байтов до публикации.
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
        try { Invalidated?.Invoke(); } catch { /* Ошибка наблюдателя не может повторить эффекты EWS или БД. */ }
    }

    /// <summary>Закрывает единственную подписку и ожидает освобождения владения обработчиками.</summary>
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
