using System.Collections.Immutable;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходная принадлежность бесед logEmail оператору и изображению, независимая от содержимого почтового ящика.</summary>
public interface IMailConversationCatalog
{
    /// <summary>Читает не более 100 различных идентификаторов бесед и закрытое продолжение без загрузки тел писем.</summary>
    ValueTask<MailConversationCatalogPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token);
    /// <summary>Перепроверяет текущую принадлежность беседы перед отложенным чтением сообщения.</summary>
    ValueTask<bool> ContainsAsync(int actorId, int imageId, string conversationId, CancellationToken token);
}
/// <summary>Закрытое продолжение SQL-каталога и фактические разрешённые идентификаторы бесед; не диагностические данные.</summary>
public sealed record MailConversationCatalogPage(ImmutableArray<string> ConversationIds, string? Continuation)
{
    /// <summary>Исключает идентификаторы почтового ящика из случайного форматирования.</summary>
    public override string ToString() => nameof(MailConversationCatalogPage);
}
/// <summary>Существующий интерфейс чтения и подписки почтового ящика EWS 2010/2013, изолированный от SQL и администрирования учётной записи.</summary>
public interface IEwsConversationReader
{
    /// <summary>Читает одну ограниченную страницу настроенных разрешённых папок, ограниченную переданными беседами каталога.</summary>
    ValueTask<MailConversationPage> ReadAsync(int actorId, ImmutableArray<string> conversations, string? continuation, CancellationToken token);
    /// <summary>Перепроверяет фактическую беседу элемента и область почтового ящика перед возвратом одного тела и метаданных вложений.</summary>
    ValueTask<MailMessage> ReadMessageAsync(int actorId, MailConversation selection, CancellationToken token);
    /// <summary>Копирует одно файловое вложение после новой проверки доступа в закрытый промежуточный поток вызывающей стороны.</summary>
    /// <remarks>No path is accepted. Caller must discard partial output on failure and explicitly publish only
    /// after success. Reading history never calls this method automatically.</remarks>
    ValueTask<long> CopyAttachmentAsync(int actorId, MailConversation selection, string attachmentId, Stream destination, CancellationToken token)
        => ValueTask.FromException<long>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Передаёт одну управляемую ограниченную потоковую подписку; уведомления не отправляют сообщения и не записывают предметный аудит.</summary>
    ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token);
}

/// <summary>Отложенно объединяет исходную SQL-принадлежность с содержимым EWS; без загрузки всего ящика и подстановки тела из SQL.</summary>
/// <remarks>Continuations contain only read cursors, never authority. Every page re-reads its actual catalog,
/// and each body read rechecks conversation membership; the EWS owner additionally validates actual ItemId.
/// The enclosing session supplies finite cancellation and owns the transferred subscription.</remarks>
public sealed class MailConversationSource(IMailConversationCatalog catalog, IEwsConversationReader mailbox) : IMailConversationSource
{
    /// <inheritdoc />
    public async ValueTask<MailConversationPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token)
    {
        if (actorId <= 0 || imageId <= 0 || continuation?.Length > 2048) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        Cursor cursor;
        try { cursor = continuation is null ? new(null, null) : JsonSerializer.Deserialize<Cursor>(continuation) ?? throw new InvalidDataException(); }
        catch { throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
        if (continuation?.Length > 2048 || cursor.Catalog?.Length > 128 || cursor.Mailbox?.Length > 1024)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var allowed = await catalog.ReadAsync(actorId, imageId, cursor.Catalog, token).ConfigureAwait(false);
        if (allowed is null || allowed.ConversationIds.IsDefault || allowed.ConversationIds.Length > 100 || allowed.Continuation?.Length > 128 ||
            allowed.ConversationIds.Any(x => x is not { Length: > 0 and <= 2048 })) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var page = allowed.ConversationIds.IsEmpty ? new MailConversationPage([], null) :
            await mailbox.ReadAsync(actorId, allowed.ConversationIds, cursor.Mailbox, token).ConfigureAwait(false);
        if (page is null || page.Items.IsDefault || page.Items.Length > 100 || page.Continuation?.Length > 1024 ||
            page.Items.Any(x => x is null || !allowed.ConversationIds.Contains(x.ConversationId)))
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        string? next = page.Continuation is not null ? JsonSerializer.Serialize(new Cursor(cursor.Catalog, page.Continuation)) :
            allowed.Continuation is not null ? JsonSerializer.Serialize(new Cursor(allowed.Continuation, null)) : null;
        if (next?.Length > 2048) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        return page with { Continuation = next };
    }
    /// <inheritdoc />
    public async ValueTask<MailMessage> ReadMessageAsync(int actorId, int imageId, MailConversation selection, CancellationToken token)
    {
        if (!await catalog.ContainsAsync(actorId, imageId, selection.ConversationId, token).ConfigureAwait(false))
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        return await mailbox.ReadMessageAsync(actorId, selection, token).ConfigureAwait(false);
    }
    /// <inheritdoc />
    public ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token) =>
        mailbox.SubscribeAsync(actorId, invalidate, token);
    /// <inheritdoc />
    public async ValueTask<long> CopyAttachmentAsync(int actorId, int imageId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token)
    {
        if (!await catalog.ContainsAsync(actorId, imageId, selection.ConversationId, token).ConfigureAwait(false))
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        return await mailbox.CopyAttachmentAsync(actorId, selection, attachmentId, destination, token).ConfigureAwait(false);
    }
    private sealed record Cursor(string? Catalog, string? Mailbox);
}
