using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Постраничный аналог sp_ПраваНаДокумент для SQL 2008 R2 с независимо проверенным зафиксированным источником документа.</summary>
/// <remarks>Preserves ТипПрав&gt;0, Login&lt;&gt;'' and employee!=143, and raw work EXISTS used by the source procedure.
/// Russian employee caption is source behavior. View list sorting is by employee caption/ID. No role/substitute/recipient
/// filter is substituted. DataAccess owns the read connection and reader; no stored rights/grants are mutated.</remarks>
public sealed class SqlDocumentRightsReader(IDatabaseExecutor database) : IDocumentRightsReader
{
    /// <inheritdoc />
    public async Task<DocumentRightsPage?> ReadAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if (page.Size > 100) throw new ArgumentOutOfRangeException(nameof(page));
        var values = SqlDocumentPropertyStore.Parameters(context, documentId, out var prelude, out var filter);
        values["Offset"] = page.Offset; values["EndRow"] = checked(page.Offset + page.Size + 1);
        var rows = await database.QueryAsync<RightRow>("Document.Rights", DocumentPropertySql.Actor + prelude + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @DocumentId
                AND ({{filter}}))
            RETURN;
            ;
            WITH Rights AS (
                SELECT rights.КодСотрудника AS EmployeeId, employee.Сотрудник AS Caption, CONVERT (bit, CASE WHEN EXISTS (
                        SELECT 1
                        FROM dbo.ДокументыВРаботе work
                        WHERE work.КодДокумента = @DocumentId
                        AND work.КодСотрудника = rights.КодСотрудника) THEN 1
                    ELSE 0
                    END) AS InWork
                FROM dbo.ПраваДокументы rights
                INNER
                JOIN Инвентаризация.dbo.Сотрудники employee ON employee.КодСотрудника = rights.КодСотрудника
                WHERE rights.КодДокумента = @DocumentId
                AND rights.ТипПрав > 0
                AND employee.Login <> ''
                AND rights.КодСотрудника <> 143),
            Ordered AS (
                SELECT *, ROW_NUMBER () OVER (
                    ORDER BY Caption, EmployeeId) AS RowNumber
                FROM Rights)
            SELECT p.EmployeeId,
            p.Caption,
            p.InWork
            FROM (
                SELECT 1 AS Anchor) a
            LEFT
            JOIN Ordered p ON p.RowNumber > @Offset
            AND p.RowNumber <= @EndRow
            ORDER BY p.RowNumber;
            """, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var items = rows.Where(x => x.EmployeeId is not null).ToArray();
        return new(items.Take(page.Size).Select(x => new DocumentRightEmployee(x.EmployeeId!.Value, x.Caption!, x.InWork)).ToArray(), items.Length > page.Size);
    }
    private sealed record RightRow(int? EmployeeId, string? Caption, bool InWork);
}
