using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Прежний контракт представления и типа FaxRecipientDALC на независимо переданном исполнителе DS_person.</summary>
/// <remarks>No resolver, document fallback, metadata probes, directory writes or contact normalization.
/// Paging is a bounded read extension of the original view join, compatible with SQL 2008 R2.</remarks>
public sealed class SqlFaxRecipientReader(IDatabaseExecutor persons) : IFaxRecipientReader
{
    private const string Identity = """
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            AND КодСотрудника = @ActorId)
        RETURN;
        """;
    private const string Fields = """
        K.КодКонтакта AS ContactId,K.КодЛица AS PersonId,K.КодСвязиЛиц AS PersonLinkId,
        Л.Кличка AS Name,K.Контакт AS Number,K.Примечание AS Description,
        ТК.КодТипаКонтакта AS ContactTypeId,ТК.Категория AS Category
        """;
    private const string Source = """
        FROM dbo.vwКонтактыЛица K INNER JOIN dbo.ТипыКонтактов ТК ON K.КодТипаКонтакта=ТК.КодТипаКонтакта
        INNER JOIN dbo.vwЛица Л ON K.КодЛица=Л.КодЛица
        """;

    /// <inheritdoc />
    public async Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token)
    {
        if (!query.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await persons.QueryAsync<Row>("Fax.Recipients.Search", Identity + ";WITH Contacts AS (SELECT " + Fields +
            ",ROW_NUMBER() OVER(ORDER BY K.КодКонтакта,K.КодЛица) AS RowNum " + Source + """
             WHERE ТК.Категория=3 AND (@PersonId IS NULL OR K.КодЛица=@PersonId)
               AND (@Prefix=N'' OR Л.Кличка LIKE @Prefix ESCAPE N'~' OR K.Контакт LIKE @Prefix ESCAPE N'~'
                    OR K.Примечание LIKE @Prefix ESCAPE N'~'))
            SELECT TOP(51) ContactId,PersonId,PersonLinkId,Name,Number,Description,ContactTypeId,Category
            FROM Contacts WHERE RowNum>@Offset AND RowNum<=@End ORDER BY RowNum;
            """, new { query.ActorId, query.PersonId, Prefix = Prefix(query.Prefix), query.Offset, End = query.Offset + 51 }, token).ConfigureAwait(false);
        if (rows.Count > 51) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (rows.Select(item => (item.ContactId, item.PersonId)).Distinct().Count() != rows.Count)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return new(rows.Take(50).Select(Map).OfType<FaxRecipient>().ToImmutableArray(), rows.Count > 50);
    }

    /// <inheritdoc />
    public async Task<FaxRecipient?> ReadAsync(int actorId, int contactId, CancellationToken token, int? personId = null)
    {
        if (actorId <= 0 || contactId <= 0 || personId is <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await persons.QueryAsync<Row>("Fax.Recipients.Read", Identity + "SELECT TOP(2) " + Fields + " " + Source +
            " WHERE K.КодКонтакта=@ContactId AND (@PersonId IS NULL OR K.КодЛица=@PersonId) AND ТК.Категория=3;",
            new { ActorId = actorId, ContactId = contactId, PersonId = personId }, token).ConfigureAwait(false);
        if (rows.Count != 1) return null;
        var result = Map(rows[0]);
        return result?.ContactId == contactId && (!personId.HasValue || result.PersonId == personId) ? result : null;
    }
    private static string Prefix(string value) => value.Length == 0 ? "" : value.Replace("~", "~~").Replace("%", "~%")
        .Replace("_", "~_").Replace("[", "~[") + "%";
    private static FaxRecipient? Map(Row row)
    {
        if (row.ContactId <= 0 || row.PersonId <= 0 || row.Category != 3 || row.ContactTypeId <= 0)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (string.IsNullOrWhiteSpace(row.Number)) return null;
        var result = new FaxRecipient(row.ContactId, row.PersonId, row.PersonLinkId,
            string.IsNullOrWhiteSpace(row.Name) ? "#" + row.PersonId : row.Name, row.Number ?? "", row.Description ?? "", row.ContactTypeId, row.Category);
        if (!result.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return result;
    }
    /// <summary>Точные выбранные прежние столбцы; необязательные подписи null остаются необязательными.</summary>
    public sealed record Row(int ContactId, int PersonId, int? PersonLinkId, string? Name, string? Number,
        string? Description, int ContactTypeId, int Category);
}
