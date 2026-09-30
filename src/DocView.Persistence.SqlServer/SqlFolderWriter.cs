using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Creates and renames own folders through the legacy authorized view, retaining audit/nested-set/UDP trigger behavior.</summary>
/// <remarks>
/// WorkFolderNode forbids substituted owners even if the view permits their reads. Recheck SID ownership in the write
/// transaction, lock the selected folder for rename or the global nested set for creation until commit,
/// then return the actual varchar(50) value after legacy conversion.
/// No schema changes, NOLOCK, retries or emulated production notifications. PostgreSQL needs its own provider.
/// Uses SQL Server 2008 R2 syntax; runtime/driver compatibility still needs that server.
/// </remarks>
public sealed class SqlFolderWriter(ITransactionalDatabaseExecutor database) : IFolderWriter, IFolderCreator
{
    /// <inheritdoc />
    public async Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string name, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await database.WriteAsync<FolderRow>("Folder.Create", CreateSql,
                new { parent.EmployeeId, ParentId = parent.FolderId, Name = name }, cancellationToken).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(new(row.EmployeeId, row.Id), row.ParentId, row.Name, row.SortOrder);
        }
        catch (DatabaseFailureException error) { throw new FolderWriteException(error.OperationId.ToString("N")); }
    }

    /// <inheritdoc />
    public async Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string name, CancellationToken cancellationToken)
    {
        if (folder.FolderId is null) return null;
        try
        {
            var rows = await database.WriteAsync<FolderRow>("Folder.Rename", RenameSql,
                new { folder.EmployeeId, folder.FolderId, Name = name }, cancellationToken).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(new(row.EmployeeId, row.Id), row.ParentId, row.Name, row.SortOrder);
        }
        catch (DatabaseFailureException error) { throw new FolderWriteException(error.OperationId.ToString("N")); }
    }

    // The same locked row supplies authorization, mutation and returned state. Never trust the UI capability alone.
    internal const string RenameSql = """
        SET NOCOUNT ON;
        DECLARE @CurrentEmployeeId int;
        SELECT @CurrentEmployeeId=КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @@ROWCOUNT <> 1 RETURN;
        IF @CurrentEmployeeId <> @EmployeeId RETURN;
        IF NOT EXISTS(SELECT 1 FROM dbo.vwПапкиДокументов WITH (UPDLOCK, HOLDLOCK)
            WHERE КодПапкиДокументов=@FolderId AND КодСотрудника=@CurrentEmployeeId) RETURN;
        UPDATE dbo.vwПапкиДокументов SET ПапкаДокументов=@Name
            WHERE КодПапкиДокументов=@FolderId AND КодСотрудника=@CurrentEmployeeId;
        SELECT КодПапкиДокументов AS Id, КодСотрудника AS EmployeeId, Parent AS ParentId,
            ПапкаДокументов AS Name, L AS SortOrder
        FROM dbo.vwПапкиДокументов WHERE КодПапкиДокументов=@FolderId AND КодСотрудника=@CurrentEmployeeId;
        """;

    /// <summary>Serializes the global nested-set shift and preserves the legacy INSTEAD OF INSERT/audit/notification triggers.</summary>
    /// <remarks>
    /// A physical table lock through the authorized view protects L/R across owners, including legacy writers which do not use app locks.
    /// It is held only for this transaction, with the executor's cancellation/timeout. No other owner's names are returned.
    /// @@IDENTITY is intentional: SCOPE_IDENTITY/OUTPUT at the caller cannot identify the row inserted by the INSTEAD OF trigger.
    /// The audited trigger chain inserts no other identity row. Verify the returned row and parent before commit, never guess by name.
    /// </remarks>
    internal const string CreateSql = """
        SET NOCOUNT ON;
        SET ANSI_WARNINGS ON;
        DECLARE @CurrentEmployeeId int, @LockValue int, @NewId int;
        SELECT @CurrentEmployeeId=КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @@ROWCOUNT <> 1 RETURN;
        IF @CurrentEmployeeId <> @EmployeeId RETURN;
        SELECT @LockValue=MAX(R) FROM dbo.vwПапкиДокументов WITH (TABLOCKX,HOLDLOCK);
        IF @ParentId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов=@ParentId AND КодСотрудника=@CurrentEmployeeId) RETURN;
        INSERT dbo.vwПапкиДокументов(ПапкаДокументов,Parent) VALUES(@Name,@ParentId);
        SET @NewId=CONVERT(int,@@IDENTITY);
        IF NOT EXISTS(SELECT 1 FROM dbo.vwПапкиДокументов WHERE КодПапкиДокументов=@NewId
            AND КодСотрудника=@CurrentEmployeeId AND ((@ParentId IS NULL AND Parent IS NULL) OR Parent=@ParentId))
        BEGIN
            RAISERROR('Created folder identity could not be verified',16,1);
            RETURN;
        END;
        SELECT КодПапкиДокументов AS Id, КодСотрудника AS EmployeeId, Parent AS ParentId,
            ПапкаДокументов AS Name, L AS SortOrder
        FROM dbo.vwПапкиДокументов WHERE КодПапкиДокументов=@NewId AND КодСотрудника=@CurrentEmployeeId;
        """;

    private sealed record FolderRow(int Id, int EmployeeId, int? ParentId, string Name, int SortOrder);
}
