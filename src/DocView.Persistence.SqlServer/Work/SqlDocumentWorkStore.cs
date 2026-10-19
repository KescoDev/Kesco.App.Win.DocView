using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Адаптер разрешённых документов и размещений SQL Server; всё выполнение и ошибки проходят через отдельную сборку DataAccess.</summary>
/// <remarks>
/// Uses SQL 2008 R2 syntax and existing views/triggers. Real 2008 R2 driver/runtime remains unverified.
/// One query reads at most 10001 memberships; Application rejects oversized/inconsistent snapshots.
/// Add locks folder before document/membership, retains audit/read-state/UDP trigger effects and never changes archive content.
/// PostgreSQL needs its own SQL adapter. No retry; trigger UDP cannot be rolled back with SQL.
/// </remarks>
public sealed class SqlDocumentWorkStore(ITransactionalDatabaseExecutor database) : IDocumentWorkStore
{
    /// <inheritdoc />
    public async Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await database.QueryAsync<StateRow>("DocumentWork.Read", ReadSql, new { DocumentId = documentId, EmployeeId = employeeId }, cancellationToken).ConfigureAwait(false);
            return rows.Count == 0 ? null : new(documentId, rows[0].Title, employeeId,
                rows.Where(x => x.WorkItemId.HasValue).Select(x => new WorkPlacement(x.WorkItemId!.Value, new(employeeId, x.FolderId))).ToArray());
        }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    /// <inheritdoc />
    public async Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await database.WriteAsync<ReceiptRow>("DocumentWork.Add", AddSql,
                new { DocumentId = documentId, destination.EmployeeId, destination.FolderId }, cancellationToken).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(row.DocumentId, new(row.WorkItemId, new(row.EmployeeId, row.FolderId)), row.Created);
        }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    /// <summary>Читает разрешённые архивные метаданные и принадлежности одним ограниченным запросом, включая документы вне работы.</summary>
    internal const string ReadSql = WorkAuthorizationSql.Read + """
        SELECT TOP (10001) CASE WHEN d.НазваниеДокумента <> '' THEN d.НазваниеДокумента
        ELSE t.ТипДокумента
        END AS Title,
        w.КодДокументаВРаботе AS WorkItemId,
        w.КодПапкиДокументов AS FolderId
        FROM dbo.vwДокументы d
        INNER
        JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
        LEFT
        JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента = d.КодДокумента
        AND w.КодСотрудника = @EmployeeId
        WHERE d.КодДокумента = @DocumentId
        ORDER BY w.КодПапкиДокументов,
        w.КодДокументаВРаботе;
        """;
    /// <summary>Использует уникальный ключ документа, сотрудника и папки как диапазонную блокировку, исключая прежнюю гонку проверки NOLOCK и вставки.</summary>
    internal const string AddSql = WorkAuthorizationSql.Write + """
        SET NOCOUNT ON;
        DECLARE @WorkItemId int,
        @Created bit = 0;
        IF @FolderId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов WITH (HOLDLOCK)
            WHERE КодПапкиДокументов = @FolderId
            AND КодСотрудника = @EmployeeId)
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы WITH (HOLDLOCK)
            WHERE КодДокумента = @DocumentId)
        RETURN;
        SELECT @WorkItemId = КодДокументаВРаботе
        FROM dbo.vwДокументыВРаботе WITH (UPDLOCK, HOLDLOCK)
        WHERE КодДокумента = @DocumentId
        AND КодСотрудника = @EmployeeId
        AND (КодПапкиДокументов = @FolderId
            OR (КодПапкиДокументов IS NULL
                AND @FolderId IS NULL));
        IF @WorkItemId IS NULL
        BEGIN
            INSERT dbo.vwДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов) VALUES (@DocumentId, @EmployeeId,
                @FolderId);
            SET @WorkItemId = CONVERT (int, SCOPE_IDENTITY ());
            SET @Created = 1;
        END;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументыВРаботе
            WHERE КодДокументаВРаботе = @WorkItemId
            AND КодДокумента = @DocumentId
            AND КодСотрудника = @EmployeeId
            AND (КодПапкиДокументов = @FolderId
                OR (КодПапкиДокументов IS NULL
                    AND @FolderId IS NULL)))
        BEGIN
            RAISERROR ('Work placement receipt could not be verified', 16, 1);
            RETURN;
        END;
        SELECT КодДокумента AS DocumentId,
        КодДокументаВРаботе AS WorkItemId,
        КодСотрудника AS EmployeeId,
        КодПапкиДокументов AS FolderId,
        @Created AS Created
        FROM dbo.vwДокументыВРаботе
        WHERE КодДокументаВРаботе = @WorkItemId;
        """;
    private sealed record StateRow(string Title, int? WorkItemId, int? FolderId);
    private sealed record ReceiptRow(int DocumentId, int WorkItemId, int EmployeeId, int? FolderId, bool Created);
}
