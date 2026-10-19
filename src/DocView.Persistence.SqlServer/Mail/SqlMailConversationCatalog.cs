using System.Collections.Immutable;
using System.Globalization;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные идентификаторы бесед GetLogForImageAndEmploee, различённые и разбитые на страницы до чтения ящика EWS.</summary>
/// <remarks>Source VarListItem.MakeConversationDictionaryWithLogEmail skips empty and duplicate IDs and then
/// reads configured Exchange folders. This read-only adapter retains logEmail employee/image scope and existing
/// employee join; current SID must match the supplied actor. It adds no columns/writes/schema queries. SQL2008R2
/// window paging bounds results at 101. Native EWS folder/content/subscription ownership remains separate.</remarks>
public sealed class SqlMailConversationCatalog(IDatabaseExecutor database) : IMailConversationCatalog
{
    private const string Scope = """
        FROM logEmail l INNER JOIN Инвентаризация.dbo.Сотрудники ts ON l.КодСотрудника=ts.КодСотрудника
        WHERE l.КодИзображенияДокумента=@ImageId AND l.КодСотрудника=@ActorId AND ts.SID=SUSER_SID()
        """;
    /// <inheritdoc />
    public async ValueTask<MailConversationCatalogPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token)
    {
        if (actorId <= 0 || imageId <= 0 || continuation?.Length > 10 ||
            !int.TryParse(continuation ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || offset is < 0 or > 1000000)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        try
        {
            var rows = await database.QueryAsync<string>("Mail.History.Catalog", """
                ;WITH Seeds AS(SELECT l.ИдентификаторБеседы AS Id,MAX(l.ВремяОтправки) AS SentAt,MAX(l.КодEmail) AS LastId
                """ + Scope + """
                AND l.ИдентификаторБеседы IS NOT NULL AND l.ИдентификаторБеседы<>'' GROUP BY l.ИдентификаторБеседы),
                Numbered AS(SELECT Id,ROW_NUMBER() OVER(ORDER BY SentAt DESC,LastId DESC) AS Position FROM Seeds)
                SELECT Id FROM Numbered WHERE Position>@Offset AND Position<=@End ORDER BY Position;
                """, new { ActorId = actorId, ImageId = imageId, Offset = offset, End = offset + 101 }, token).ConfigureAwait(false);
            if (rows.Count > 101 || rows.Any(x => x is not { Length: > 0 and <= 2048 }) || rows.Distinct(StringComparer.Ordinal).Count() != rows.Count)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return new([.. rows.Take(100)], rows.Count > 100 ? (offset + 100).ToString(CultureInfo.InvariantCulture) : null);
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
    }
    /// <inheritdoc />
    public async ValueTask<bool> ContainsAsync(int actorId, int imageId, string conversationId, CancellationToken token)
    {
        if (actorId <= 0 || imageId <= 0 || conversationId is not { Length: > 0 and <= 2048 }) return false;
        try
        {
            var rows = await database.QueryAsync<int>("Mail.History.Membership", """
                SELECT TOP (1) 1 
                """ + Scope + " AND l.ИдентификаторБеседы=@ConversationId;",
                new { ActorId = actorId, ImageId = imageId, ConversationId = new DbString { Value = conversationId, IsAnsi = true, Length = conversationId.Length } }, token).ConfigureAwait(false);
            return rows.Count == 1 && rows[0] == 1;
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
    }
}
