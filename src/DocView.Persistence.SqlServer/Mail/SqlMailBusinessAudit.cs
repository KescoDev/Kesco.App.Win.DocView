using System.Collections.Immutable;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная матрица записи LogEmailDALC и связь EWS без администрирования адресов отправителя и записи новых столбцов.</summary>
/// <remarks>B14 native mail preparation calls only after current Email/source validation. Inserts each original
/// image/recipient pair sequentially under existing autocommit behavior; partial audit failure prevents send
/// but does not invent rollback of earlier legacy rows. Sender/name/body are required private BUSINESS audit
/// values, never diagnostic logs. Server-owned send time/editor/default/trigger fields are omitted. Correlation
/// updates only the two original identifiers. DataAccess owns finite I/O, connections, errors; no retry/schema query.</remarks>
public sealed class SqlMailBusinessAudit(INonTransactionalDatabaseExecutor database) : IMailBusinessAudit
{
    /// <inheritdoc />
    public async ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || request.Plan.Transport != OutputTransport.Email)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var result = ImmutableArray.CreateBuilder<MailAuditRow>();
        try
        {
            foreach (var item in request.Plan.Items)
            {
                if (item.ReviewedFacts.Source is not ArchiveOutputSource archive) continue;
                for (int index = 0; index < request.Draft.Recipients.Length; index++)
                {
                    var recipient = request.Draft.Recipients[index];
                    string personColumn = recipient.PersonId is null ? "" : "КодЛицаПолучателя,";
                    string subordinateColumn = recipient.SubordinatePersonId is null ? "" : "КодЛицаПолучателяПодчинённого,";
                    string personValue = recipient.PersonId is null ? "" : "@PersonId,";
                    string subordinateValue = recipient.SubordinatePersonId is null ? "" : "@SubordinatePersonId,";
                    var ids = await database.ExecuteNonAtomicAsync<int>("Mail.Audit.Create", $$"""
                        INSERT logEmail (КодДокумента, КодИзображенияДокумента, КодСотрудника, Отправитель, EmailОтправителя, Получатель,
                            EmailПолучателя, {{personColumn}}{{subordinateColumn}}ТемаПисьма, ТекстПисьма) VALUES (@DocId, @ImageId,
                            @ActorId, @SenderName, @SenderEmail, @RecipientName, @RecipientEmail, {{personValue}}{{subordinateValue}}@Subject,
                            @Body);
                        SELECT CONVERT (int, SCOPE_IDENTITY ());
                        """, new
                    {
                        DocId = archive.DocumentId, ImageId = archive.ImageId, request.Draft.ActorId,
                        SenderName = request.Draft.Sender.Name, SenderEmail = request.Draft.Sender.Address,
                        RecipientName = recipient.Name, RecipientEmail = Ansi(recipient.Address), recipient.PersonId, recipient.SubordinatePersonId,
                        request.Draft.Subject, Body = request.Draft.HtmlBody
                    }, token).ConfigureAwait(false);
                    if (ids.Count != 1 || ids[0] <= 0) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
                    result.Add(new(request.Draft.IntentId, item.ReviewedFacts.ItemId, request.Draft.ActorId, index, ids[0]));
                }
            }
            return result.ToImmutable();
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.AuditFailed); }
    }
    /// <inheritdoc />
    public async ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversationId, string itemId, CancellationToken token)
    {
        if (rows.IsDefault || rows.Length > 10000 || rows.Any(x => x is null || x.IntentId == Guid.Empty || x.ItemId == Guid.Empty || x.ActorId <= 0 || x.LogEmailId <= 0 || x.RecipientIndex is < 0 or >= 100) ||
            rows.Select(x => (x.IntentId, x.ActorId)).Distinct().Count() > 1 ||
            rows.Select(x => (x.ItemId, x.RecipientIndex)).Distinct().Count() != rows.Length ||
            rows.Select(x => x.LogEmailId).Distinct().Count() != rows.Length || conversationId is not { Length: > 0 and <= 2048 } || itemId is not { Length: > 0 and <= 2048 })
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        try
        {
            foreach (var row in rows)
            {
                var changed = await database.ExecuteNonAtomicAsync<int>("Mail.Audit.Correlate", """
                    UPDATE logEmail SET ИдентификаторБеседы = @ConversationId,
                    ИдентификаторПисьма = @ItemId
                    WHERE КодEmail = @Id;
                    SELECT @@ROWCOUNT;
                    """, new { Id = row.LogEmailId, ConversationId = Ansi(conversationId), ItemId = Ansi(itemId) }, token).ConfigureAwait(false);
                if (changed.Count != 1 || changed[0] != 1) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            }
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.AuditFailed); }
    }
    private static DbString Ansi(string value) => new() { Value = value, IsAnsi = true, Length = value.Length };
}
