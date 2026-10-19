using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходный идентификатор аудита архивного изображения и получателя для владельцев отметок почты и связи UID.</summary>
public sealed record MailAuditRow(Guid IntentId, Guid ItemId, int ActorId, int RecipientIndex, int LogEmailId);
/// <summary>Исходный предметный аудит, отдельный от закрытого журнала отправки и диагностического журнала.</summary>
public interface IMailBusinessAudit
{
    /// <summary>Создаёт исходные строки LogEmail для пар выбранных архивных изображений и получателей; локальные файлы не создают выдуманных архивных строк.</summary>
    ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token);
    /// <summary>Связывает точные исходные строки с фактическими EWS ConversationId и ItemId после сверки UID.</summary>
    ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversationId, string itemId, CancellationToken token);
}
