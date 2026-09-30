using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Renames own folders through the legacy authorized view, retaining audit/nested-set/UDP trigger behavior.</summary>
/// <remarks>
/// WorkFolderNode forbids substituted owners even if the view permits their reads. Recheck SID ownership in the write
/// transaction, lock the selected folder until commit, then return the actual varchar(50) value after legacy conversion.
/// No schema changes, NOLOCK, retries or emulated production notifications. PostgreSQL needs its own provider.
/// Uses SQL Server 2008 R2 syntax; runtime/driver compatibility still needs that server.
/// </remarks>
public sealed class SqlFolderWriter(ITransactionalDatabaseExecutor database) : IFolderWriter
{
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

    private sealed record FolderRow(int Id, int EmployeeId, int? ParentId, string Name, int SortOrder);
}
