using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Source PrintDataDALC/GetDocPrintTypes reads against vwПечатныеФормы; no printing or document writes.</summary>
/// <remarks>The view controls form availability; SQL2008R2-compatible paging and escaped LIKE are isolated here.
/// Exact names use binary collation and length so distinct case/trailing-space values are not collapsed.
/// DataAccess owns connections, cancellation, errors and timeouts; actual production view rights remain external.</remarks>
public sealed partial class SqlCatalogStore : IPrintedFormLookupReader
{
    /// <inheritdoc />
    public Task<LookupPage> ReadPrintableTypesAsync(string text, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<LookupEntry>("Catalog.PrintableTypes", TypeLanguage + """
            ;
            WITH Types AS (
                SELECT type.КодТипаДокумента AS Id, COALESCE (CASE WHEN @Language = 'ru' THEN type.ТипДокумента
                    ELSE type.TypeDoc
                    END, dbo.fn_СинонимыТиповДокументов (type.КодТипаДокумента, @Language)) AS Caption
                FROM dbo.ТипыДокументов type
                WHERE EXISTS (
                    SELECT 1
                    FROM dbo.vwПечатныеФормы form
                    WHERE form.КодТипаДокумента = type.КодТипаДокумента)),
            Ordered AS (
                SELECT Id, Caption, ROW_NUMBER () OVER (
                    ORDER BY Caption, Id) AS RowNumber
                FROM Types
                WHERE Caption <> N''
                AND Caption LIKE @Pattern ESCAPE N'~')
            SELECT Id,
            Caption
            FROM Ordered
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow
            ORDER BY RowNumber;
            """, PrintParameters(text, page), token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<LookupPage> ReadPrintedFormsAsync(int? typeId, string text, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var parameters = PrintParameters(text, page); parameters["TypeId"] = typeId;
        var rows = await database.QueryAsync<LookupEntry>("Catalog.PrintedForms", TypeLanguage + """
            ;
            WITH Forms AS (
                SELECT MIN (КодПечатнойФормы) AS Id, ПечатнаяФорма COLLATE Latin1_General_BIN2 AS Caption
                FROM dbo.vwПечатныеФормы
                WHERE КодПечатнойФормы > 0
                AND DATALENGTH (ПечатнаяФорма) > 0
                AND (@TypeId IS NULL
                    OR КодТипаДокумента = @TypeId)
                AND ПечатнаяФорма LIKE @Pattern ESCAPE N'~'
                GROUP BY ПечатнаяФорма COLLATE Latin1_General_BIN2, DATALENGTH (ПечатнаяФорма)),
            Ordered AS (
                SELECT Id, Caption, ROW_NUMBER () OVER (
                    ORDER BY Caption, DATALENGTH (Caption), Id) AS RowNumber
                FROM Forms)
            SELECT Id,
            Caption
            FROM Ordered
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow
            ORDER BY RowNumber;
            """, parameters, token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    private static Dictionary<string, object?> PrintParameters(string text, PageRequest page) => new()
    {
        ["Pattern"] = "%" + text.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[").Replace("]", "~]") + "%",
        ["Offset"] = page.Offset, ["EndRow"] = page.Offset + page.Size + 1
    };
}
