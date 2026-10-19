using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный справочник недавних лиц PersonBlock и его явное действие UsePerson через исходные разрешённые представления.</summary>
/// <remarks>No DDL. The existing trigger owns SID resolution, code validation, UTC timestamps and the 200-item cap.
/// Each explicit Remember runs in DataAccess's transaction; no retry or raw exception exposure. All query text is
/// SQL2008R2-compatible; literal patterns/ID batches are parameters and connections never leave DataAccess.</remarks>
public sealed partial class SqlCatalogStore : ISearchPersonDirectory
{
    /// <inheritdoc />
    public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        if (search.Words.Count == 0) return new LookupPage([], false);
        var parameters = new Dictionary<string, object?> { ["Offset"] = page.Offset, ["EndRow"] = page.Offset + page.Size + 1 };
        string Escape(string text) => text.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[").Replace("]", "~]");
        parameters["Start"] = Escape(search.Words[0]) + "%";
        for (int i = 0; i < search.Words.Count; i++) parameters["Word" + i] = "% " + Escape(search.Words[i]) + "%";
        string predicate = "(person.КличкаRL LIKE @Start ESCAPE N'~' OR person.КличкаRL LIKE @Word0 ESCAPE N'~')" +
            string.Concat(Enumerable.Range(1, search.Words.Count - 1).Select(i => " AND person.КличкаRL LIKE @Word" + i + " ESCAPE N'~'"));
        var rows = await database.QueryAsync<LookupEntry>("Catalog.RecentPersons", TypeLanguage + """
            ;
            WITH Persons AS (
                SELECT person.КодЛица AS Id, person.Кличка AS Caption, ROW_NUMBER () OVER (
                    ORDER BY person.Кличка, person.КодЛица) AS RowNumber
                FROM dbo.vwЛицаИспользуемые recent
                JOIN Справочники.dbo.vwЛица person ON person.КодЛица = recent.КодЛица
                WHERE
            """ + " " + predicate + """
            ) SELECT Id,Caption FROM Persons WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;
            """, parameters, token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Translate(async () =>
    {
        string xml = new System.Xml.Linq.XElement("ids", ids.Select(id => new System.Xml.Linq.XElement("id", id))).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        return await database.QueryAsync<LookupEntry>("Catalog.SearchPersonNames", TypeLanguage + """
            DECLARE @Names xml = CONVERT (xml, @Ids);
            SELECT person.КодЛица AS Id,
            person.Кличка AS Caption
            FROM Справочники.dbo.vwЛица person
            JOIN @Names.nodes ('/ids/id') n (item) ON person.КодЛица = n.item.value ('.', 'int');
            """, new { Ids = xml }, token).ConfigureAwait(false);
    });
    /// <inheritdoc />
    public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.WriteAsync<bool>("Catalog.RememberSearchPerson", TypeLanguage + """
            IF NOT EXISTS (
                SELECT 1
                FROM Справочники.dbo.vwЛица
                WHERE КодЛица = @Id)
            BEGIN
                SELECT CONVERT (bit, 0);
                RETURN;
            END;
            INSERT dbo.vwЛицаИспользуемые (КодЛица) VALUES (@Id);
            SELECT CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwЛицаИспользуемые
                    WHERE КодЛица = @Id) THEN 1
                ELSE 0
                END);
            """, new { Id = id }, token).ConfigureAwait(false);
        return rows.Count == 1 && rows[0];
    });
}
