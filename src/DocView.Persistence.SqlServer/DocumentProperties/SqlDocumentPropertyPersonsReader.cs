using System.Collections.Immutable;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Область имён, ролей и датированных карточек лиц свойств SQL 2008 R2 с исходными включительным From и исключительным To.</summary>
/// <remarks>DataAccess owns all readers/connections. Original document origin and person/card views reauthorize each
/// request. No raw directory name fallback, implicit recent-use DML, schema changes or whole-directory materialization.</remarks>
public sealed class SqlDocumentPropertyPersonsReader(IDatabaseExecutor database) : IDocumentPropertyPersonsReader
{
    /// <inheritdoc />
    public async Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int documentId, DateOnly? date,
        ImmutableArray<DocumentPropertyPersonIdentity> identities, PageRequest page, CancellationToken token)
    {
        if (identities.IsDefault || identities.Length > 1024 || identities.Any(x => x.PersonId <= 0) ||
            identities.Select(x => x.PersonId).Distinct().Count() != identities.Length || page.Size > 100 || date?.Year < 1753)
            throw new ArgumentException("Invalid property person IDs/page.");
        var values = SqlDocumentPropertyStore.Parameters(context, documentId, out var prelude, out var filter);
        values["PersonDate"] = date?.ToDateTime(TimeOnly.MinValue); values["Offset"] = page.Offset; values["EndRow"] = checked(page.Offset + page.Size + 1);
        values["People"] = new XElement("People", identities.Select(x => new XElement("P", new XAttribute("Id", x.PersonId),
            new XAttribute("Position", x.Position), new XAttribute("Locked", x.Locked ? 1 : 0)))).ToString(SaveOptions.DisableFormatting);
        string sql = DocumentPropertySql.Actor + prelude + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @DocumentId
                AND ({{filter}}))
            RETURN;
            DECLARE @PeopleXml xml = CONVERT (xml, @People);
            ;
            WITH People AS (
                SELECT p.value ('@Id', 'int') AS PersonId, p.value ('@Position', 'tinyint') AS Position, p.value ('@Locked',
                    'bit') AS Locked
                FROM @PeopleXml.nodes ('/People/P') n (p)),
            Display AS (
                SELECT p.PersonId, p.Position, p.Locked, person.Кличка AS Caption, CASE WHEN person.КодЛица IS NULL THEN NULL WHEN @PersonDate IS NULL THEN CAST (1 AS bit) WHEN EXISTS (
                    SELECT 1
                    FROM Справочники.dbo.vwКарточкиЮрЛиц card
                    WHERE card.КодЛица = p.PersonId
                    AND card.[От] <= @PersonDate
                    AND @PersonDate < card.[До])
                OR EXISTS (
                    SELECT 1
                    FROM Справочники.dbo.vwКарточкиФизЛиц card
                    WHERE card.КодЛица = p.PersonId
                    AND card.[От] <= @PersonDate
                    AND @PersonDate < card.[До]) THEN CAST (1 AS bit)
                ELSE CAST (0 AS bit)
                END AS ValidAtDate
                FROM People p
                LEFT
                JOIN Справочники.dbo.vwЛица person ON person.КодЛица = p.PersonId),
            Ordered AS (
                SELECT *, ROW_NUMBER () OVER (
                    ORDER BY Position, Caption, PersonId) AS RowNumber
                FROM Display)
            SELECT p.PersonId,
            p.Position,
            p.Locked,
            p.Caption,
            p.ValidAtDate
            FROM (
                SELECT 1 AS Anchor) a
            LEFT
            JOIN Ordered p ON p.RowNumber > @Offset
            AND p.RowNumber <= @EndRow
            ORDER BY p.RowNumber;
            """;
        var rows = await database.QueryAsync<PersonRow>("Properties.Persons", sql, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var items = rows.Where(x => x.PersonId is not null).ToArray();
        return new(items.Take(page.Size).Select(x => new DocumentPropertyPersonDisplay(x.PersonId!.Value, x.Position, x.Locked, x.Caption, x.ValidAtDate)).ToImmutableArray(), items.Length > page.Size);
    }
    private sealed record PersonRow(int? PersonId, byte Position, bool Locked, string? Caption, bool? ValidAtDate);
}
