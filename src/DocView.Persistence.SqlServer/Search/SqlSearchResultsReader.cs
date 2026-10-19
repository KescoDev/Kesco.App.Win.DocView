using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный адаптер FoundNode только для чтения; прямое чтение сохранённых запросов не заменяет сохранённое найденное.</summary>
/// <remarks>SQL2008R2 ROW_NUMBER pages and original authorization views only. DataAccess owns connections/readers;
/// calls are not a transaction snapshot. Every content read repeats the exact source scope. No DDL or implicit retry.</remarks>
public sealed class SqlSearchResultsReader(ITransactionalDatabaseExecutor database) : ISearchResultsReader
{
    /// <inheritdoc />
    public Task<int?> LocateQueryAsync(int employeeId, int queryId, CancellationToken token) => Translate(async () =>
        (await database.QueryAsync<int?>("SearchResults.LocateQuery", """
            ;
            WITH Ordered AS (
                SELECT КодЗапроса, ROW_NUMBER () OVER (
                    ORDER BY Запрос, КодЗапроса) AS RowNumber
                FROM dbo.vwЗапросы
                WHERE КодСотрудника = @Owner)
            SELECT CONVERT (int, ((RowNumber - 1) / 100) * 100)
            FROM Ordered
            WHERE КодЗапроса = @Id;
            """, new { Owner = employeeId, Id = queryId }, token).ConfigureAwait(false)).SingleOrDefault());
    /// <inheritdoc />
    public Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var query = context switch { SavedQueryDocumentContext saved => saved.Query, AdHocQueryDocumentContext direct => direct.Query,
            SearchLinkedPreviewContext related => related.Origin.Query, _ => null };
        if (query is not null)
            await new SqlFoundSearchStore(database).EnsureHierarchyAsync(query, token).ConfigureAwait(false);
        var parameters = new Dictionary<string, object?> { ["SearchOffset"] = page.Offset, ["SearchEnd"] = checked(page.Offset + page.Size + 1) };
        var scope = SearchResultsSql.For(context, parameters);
        var rows = await database.QueryAsync<Row>("SearchResults.List", scope.Prelude + $$"""
            ;
            WITH Visible AS (
                SELECT {{SearchResultsSql.Columns}}, CAST (CASE WHEN {{SqlFoundSearchStore.MissingContent("d.КодДокумента")}} THEN 1
                    ELSE 0
                    END AS bit) AS ContentMissing, CAST (CASE WHEN {{SqlFoundSearchStore.SignatureWithoutForm("d.КодДокумента")}} THEN 1
                    ELSE 0
                    END AS bit) AS SignatureWithoutForm
                FROM dbo.vwДокументы d
                JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
                WHERE {{scope.Predicate}}),
            Ordered AS (
                SELECT *, ROW_NUMBER () OVER (
                    ORDER BY {{DocumentOrderSql.For(page.Sort,"DocumentDate DESC,DocumentId DESC")}}) AS RowNumber
                FROM Visible)
            SELECT DocumentId,
            Title,
            TypeName,
            Number,
            DocumentDate,
            Description,
            IsRead,
            MainImageId,
            AccountingMarks,
            ContentMissing,
            SignatureWithoutForm
            FROM Ordered
            WHERE RowNumber > @SearchOffset
            AND RowNumber <= @SearchEnd
            ORDER BY RowNumber;
            """, parameters, token).ConfigureAwait(false);
        return new FoundDocumentPage(rows.Take(page.Size).Select(x => x.Document()).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int documentId, CancellationToken token) => Translate(async () =>
    {
        var parameters = new Dictionary<string, object?> { ["SearchDocument"] = documentId }; var scope = SearchResultsSql.For(context, parameters);
        return (await database.QueryAsync<DocumentDetails>("SearchResults.Card", scope.Prelude + $$"""
            SELECT d.КодДокумента AS DocumentId,
            COALESCE (NULLIF (d.НазваниеДокумента, N''), CASE WHEN @SearchLanguage = 'ru' THEN type.ТипДокумента
                ELSE type.TypeDoc
                END, N'') AS Title,
            COALESCE (CASE WHEN @SearchLanguage = 'ru' THEN type.ТипДокумента
                ELSE type.TypeDoc
                END, N'') AS TypeName,
            COALESCE (d.НомерДокумента, N'') AS Number,
            d.ДатаДокумента AS DocumentDate,
            COALESCE (d.Описание, N'') AS Description,
            d.Защищен AS Protection,
            d.КодИзображенияДокументаОсновного AS MainImageId,
            d.Сохранено AS SavedAt,
            d.Изменено AS ModifiedAt
            FROM dbo.vwДокументы d
            JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
            WHERE d.КодДокумента = @SearchDocument
            AND {{scope.Predicate}};
            """, parameters, token).ConfigureAwait(false)).SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<SavedQuerySummary>("SearchResults.QueryNames", """
            ;
            WITH Ordered AS (
                SELECT КодЗапроса AS Id, Запрос AS Name, ROW_NUMBER () OVER (
                    ORDER BY Запрос, КодЗапроса) AS RowNumber
                FROM dbo.vwЗапросы
                WHERE КодСотрудника = @Owner)
            SELECT Id,
            Name
            FROM Ordered
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow
            ORDER BY RowNumber;
            """, new { Owner = employeeId, page.Offset, EndRow = checked(page.Offset + page.Size + 1) }, token).ConfigureAwait(false);
        return new SavedQueryPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int queryId, CancellationToken token) => Translate(async () =>
        (await database.QueryAsync<SavedQuerySnapshot>("SearchResults.QueryXml", """
            SELECT КодЗапроса AS Id,
            Запрос AS Name,
            SUBSTRING (ISNULL (CONVERT (nvarchar (max), [XML]), N''), 1, 262145) AS Xml
            FROM dbo.vwЗапросы
            WHERE КодСотрудника = @Owner
            AND КодЗапроса = @Id;
            """, new { Owner = employeeId, Id = queryId }, token).ConfigureAwait(false)).SingleOrDefault());

    private sealed record Row(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate,
        string Description, bool IsRead, int? MainImageId, string AccountingMarks, bool ContentMissing, bool SignatureWithoutForm)
    {
        internal FoundDocument Document() => new(DocumentId, Title, TypeName, Number, DocumentDate)
        { Description = Description, IsRead = IsRead, MainImageId = MainImageId, AccountingMarks = AccountingMarks,
            ContentMissing = ContentMissing, SignatureWithoutForm = SignatureWithoutForm };
    }
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new ArchiveAccessException(error.OperationId.ToString(), error.Kind == DatabaseFailureKind.Timeout); }
    }
}
