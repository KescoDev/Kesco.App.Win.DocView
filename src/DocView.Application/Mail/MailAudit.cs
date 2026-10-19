using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Original archive-image/recipient audit identity used by native mail mark/UID correlation owners.</summary>
public sealed record MailAuditRow(Guid IntentId, Guid ItemId, int ActorId, int RecipientIndex, int LogEmailId);
/// <summary>Original business audit, distinct from private send journal and diagnostic logging.</summary>
public interface IMailBusinessAudit
{
    /// <summary>Creates original LogEmail rows for selected archive images/recipient pairs; local files create no invented archive rows.</summary>
    ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token);
    /// <summary>Associates exact original rows with actual EWS ConversationId/ItemId after UID reconciliation.</summary>
    ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversationId, string itemId, CancellationToken token);
}
