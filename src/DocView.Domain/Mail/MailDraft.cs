using System.Collections.Immutable;
using System.Net.Mail;

namespace DocView.Domain;

/// <summary>Зафиксированный адрес и необязательная прежняя связь контакта; не диагностические данные.</summary>
public sealed record MailRecipient(string Address, string Name, int? PersonId = null, int? SubordinatePersonId = null)
{
    /// <summary>Не допускает данные контакта в случайную диагностику.</summary>
    public override string ToString() => nameof(MailRecipient);
}

/// <summary>Одно неизменное прежнее намерение составления с точным порядком выбранных изображений и предметным HTML-содержимым.</summary>
/// <remarks>A new edit needs a new intent ID. Reply/forward identifiers are opaque EWS IDs, not URLs. SMTP,
/// Graph or administrative primary-address mutation cannot be inferred from this capture.</remarks>
public sealed record MailDraft(Guid IntentId, int ActorId, MailRecipient Sender,
    ImmutableArray<MailRecipient> Recipients, string Subject, string HtmlBody, OutputSelection Attachments,
    string? ReplyItemId = null, bool Forward = false, MailResponseContext? ResponseContext = null)
{
    /// <summary>Не допускает тело, адреса и метаданные выбора в случайную диагностику.</summary>
    public override string ToString() => nameof(MailDraft);
    /// <summary>Проверяет ограниченный прежний ввод составления без удаления неверных получателей и вложений.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && ValidAddress(Sender) &&
        !Recipients.IsDefaultOrEmpty && Recipients.Length <= 100 && Recipients.All(ValidAddress) &&
        Recipients.Select(x => x.Address).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Recipients.Length &&
        Subject is not null && !string.IsNullOrWhiteSpace(Subject) && Subject.Length <= 998 &&
        HtmlBody is not null && HtmlBody.Length <= 2 * 1024 * 1024 &&
        Attachments is not null && Attachments.Transport == OutputTransport.Email && !Attachments.Items.IsDefaultOrEmpty &&
        (!Forward || !string.IsNullOrWhiteSpace(ReplyItemId)) && (ReplyItemId is null || ReplyItemId.Length is > 0 and <= 2048) &&
        (ResponseContext is null || ResponseContext.IsValid() && ResponseContext.Selection.ItemId == ReplyItemId && ResponseContext.Forward == Forward);

    internal static bool ValidAddress(MailRecipient? recipient) => recipient is not null &&
        recipient.Address is { Length: > 0 and <= 320 } && recipient.Name is { Length: <= 512 } &&
        recipient.PersonId is null or > 0 && recipient.SubordinatePersonId is null or > 0 &&
        !recipient.Address.Any(char.IsControl) && MailAddress.TryCreate(recipient.Address, out var parsed) &&
        parsed.Address.Equals(recipient.Address, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Отложенная краткая запись беседы одного разрешённого оператора и архивного изображения.</summary>
public sealed record MailConversation(string ConversationId, string ItemId, string Subject, DateTimeOffset SentAt)
{
    /// <summary>Исключает закрытые тему и идентификаторы почтового ящика из диагностики.</summary>
    public override string ToString() => nameof(MailConversation);
}

/// <summary>Ограниченная серверная страница; продолжение является непрозрачными закрытыми данными EWS, а не непроверенным URL.</summary>
public sealed record MailConversationPage(ImmutableArray<MailConversation> Items, string? Continuation);

/// <summary>Безопасное уведомление подписки об устаревании. Дубликаты только обновляют чтение, не повторяя отправку и аудит.</summary>
public sealed record MailConversationEvent(string EventId, string ConversationId);

/// <summary>Только отложенные метаданные вложения; чтение истории не загружает тела вложений.</summary>
public sealed record MailMessageAttachment(string Id, string Name, long Length)
{
    /// <summary>Исключает закрытые имена и идентификаторы вложений из диагностики.</summary>
    public override string ToString() => nameof(MailMessageAttachment);
}

/// <summary>Одно разрешённое отложенно загружаемое тело сообщения и метаданные вложений, а не исполняемая страница браузера.</summary>
public sealed record MailMessage(string ConversationId, string ItemId, string Subject, string HtmlBody,
    ImmutableArray<MailMessageAttachment> Attachments, string? ChangeKey = null, MailRecipient? Sender = null,
    ImmutableArray<MailRecipient> ReplyTo = default)
{
    /// <summary>Исключает закрытое содержимое сообщения из диагностики.</summary>
    public override string ToString() => nameof(MailMessage);
}

/// <summary>Разрешённый снимок элемента ответа; пересылка явно включает эти исходные вложения, а не скрытый произвольный ItemId.</summary>
public sealed record MailResponseContext(int ImageId, MailConversation Selection, string ChangeKey, bool Forward,
    ImmutableArray<MailMessageAttachment> OriginalAttachments, MailRecipient? Sender, ImmutableArray<MailRecipient> ReplyTo)
{
    /// <summary>Проверяет ограниченные метаданные; реальная отправка всё равно перепроверяет принадлежность SQL, точный ChangeKey и фактическую папку.</summary>
    public bool IsValid() => ImageId > 0 && Selection is not null && Selection.ItemId is { Length: > 0 and <= 2048 } &&
        Selection.ConversationId is { Length: > 0 and <= 2048 } && ChangeKey is { Length: > 0 and <= 2048 } &&
        !OriginalAttachments.IsDefault && OriginalAttachments.Length <= 100 &&
        OriginalAttachments.All(x => x is not null && x.Id is { Length: > 0 and <= 2048 } && x.Name is { Length: <= 512 } && x.Length is >= 0 and <= 104857600) &&
        OriginalAttachments.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == OriginalAttachments.Length &&
        !ReplyTo.IsDefault && ReplyTo.Length <= 100 && ReplyTo.All(MailDraft.ValidAddress) && (Sender is null || MailDraft.ValidAddress(Sender));
    /// <inheritdoc />
    public override string ToString() => nameof(MailResponseContext);
}
