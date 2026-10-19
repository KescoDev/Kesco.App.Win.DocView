using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Создаёт, переименовывает, перемещает и удаляет собственные папки через разрешённое представление, сохраняя аудит, вложенные множества и UDP-триггеры.</summary>
/// <remarks>
/// This own-folder scope excludes substituted owners even if the view permits their reads. Recheck SID ownership in the write
/// transaction and lock the selected folder for rename or the global nested set for creation/move/deletion until commit.
/// Name writes return the actual varchar(50) value after legacy conversion. Deletion uses one batch with child-first
/// statements to preserve per-folder trigger effects; archive documents and files are retained.
/// No schema changes, NOLOCK, retries or emulated production notifications. PostgreSQL needs its own provider.
/// Uses SQL Server 2008 R2 syntax; runtime/driver compatibility still needs that server.
/// </remarks>
public sealed class SqlFolderWriter(ITransactionalDatabaseExecutor database) : IFolderWriter, IFolderCreator, IFolderDeleter, IFolderMover
{
    /// <inheritdoc />
    public async Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken cancellationToken)
    {
        if (!move.HasValidIdentities) return null;
        try
        {
            var rows = await database.WriteAsync<FolderRow>("Folder.Move", MoveSql,
                new { move.Source.EmployeeId, move.Source.FolderId, DestinationId = move.Destination.FolderId,
                    Before = move.Kind == FolderMoveKind.Before }, cancellationToken).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(new(row.EmployeeId, row.Id), row.ParentId, row.Name, row.SortOrder);
        }
        catch (DatabaseFailureException error) { throw new FolderWriteException(error.OperationId.ToString("N")); }
    }

    /// <summary>Сохраняет прежние обновления только Parent либо Parent и L; все сдвиги вложенного множества и аудит выполняет существующий триггер.</summary>
    /// <remarks>
    /// Locks the same global hierarchy as create/delete before reading source/target. Rejects hidden/inconsistent descendants
    /// and cycles. Verifies placement before the executor commits. One batch, no per-descendant network calls or copied trigger algorithm.
    /// Root is explicit null; a missing target never silently becomes root. SQL Server 2008 R2 syntax, runtime still unverified.
    /// </remarks>
    internal const string MoveSql = """
        SET NOCOUNT ON;
        DECLARE @CurrentEmployeeId int,
        @LockValue int,
        @L int,
        @R int,
        @OldParent int,
        @TargetL int,
        @TargetR int,
        @TargetParent int,
        @ParentId int;
        SELECT @CurrentEmployeeId = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        IF @CurrentEmployeeId <> @EmployeeId
        OR @FolderId IS NULL
        OR @FolderId = @DestinationId
        RETURN;
        IF @Before = 1
        AND @DestinationId IS NULL
        RETURN;
        SELECT @LockValue = MAX (R)
        FROM dbo.vwПапкиДокументов WITH (TABLOCKX, HOLDLOCK);
        SELECT @L = L,
        @R = R,
        @OldParent = Parent
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        IF @@ROWCOUNT <> 1
        RETURN;
        IF @DestinationId IS NOT NULL
        BEGIN
            SELECT @TargetL = L,
            @TargetR = R,
            @TargetParent = Parent
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @DestinationId
            AND КодСотрудника = @CurrentEmployeeId;
            IF @@ROWCOUNT <> 1
            RETURN;
            IF @TargetL >= @L
            AND @TargetR <= @R
            RETURN;
        END;
        IF @L >= @R
        OR (
            SELECT COUNT (*) * 2
            FROM dbo.vwПапкиДокументов
            WHERE КодСотрудника = @CurrentEmployeeId
            AND L >= @L
            AND R <= @R) <> @R - @L + 1
        BEGIN
            RAISERROR ('Folder subtree is inconsistent or inaccessible', 16, 1);
            RETURN;
        END;
        SET @ParentId = CASE WHEN @Before = 1 THEN @TargetParent
        ELSE @DestinationId
        END;
        IF @ParentId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @ParentId
            AND КодСотрудника = @CurrentEmployeeId)
        RETURN;
        IF @Before = 1
        UPDATE dbo.vwПапкиДокументов SET Parent = @ParentId,
        L = @TargetL
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        ELSE
        UPDATE dbo.vwПапкиДокументов SET Parent = @ParentId
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        SELECT @L = L,
        @R = R
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @FolderId
        AND ((Parent = @ParentId)
            OR (Parent IS NULL
                AND @ParentId IS NULL));
        IF @@ROWCOUNT <> 1
        BEGIN
            RAISERROR ('Moved folder parent could not be verified', 16, 1);
            RETURN;
        END;
        IF @Before = 1
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @DestinationId
            AND L = @R + 1)
        BEGIN
            RAISERROR ('Moved folder order could not be verified', 16, 1);
            RETURN;
        END;
        IF @Before = 0
        AND (@ParentId IS NULL
            OR @OldParent IS NULL
            OR @OldParent <> @ParentId)
        AND EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодСотрудника = @CurrentEmployeeId
            AND (Parent = @ParentId
                OR (Parent IS NULL
                    AND @ParentId IS NULL))
            AND L > @R)
        BEGIN
            RAISERROR ('Moved folder is not the last child', 16, 1);
            RETURN;
        END;
        SELECT КодПапкиДокументов AS Id,
        КодСотрудника AS EmployeeId,
        Parent AS ParentId,
        ПапкаДокументов AS Name,
        L AS SortOrder
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @FolderId;
        """;

    /// <inheritdoc />
    public async Task<FolderDeletion?> DeleteAsync(WorkFolderKey folder, CancellationToken cancellationToken)
    {
        if (folder.FolderId is null) return null;
        try
        {
            var rows = await database.WriteAsync<DeletionRow>("Folder.Delete", DeleteSql,
                new { folder.EmployeeId, folder.FolderId }, cancellationToken).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(folder, new(folder.EmployeeId, row.ParentId), row.DeletedFolders, row.RemovedWorkItems);
        }
        catch (DatabaseFailureException error) { throw new FolderWriteException(error.OperationId.ToString("N")); }
    }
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
        SELECT @CurrentEmployeeId = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        IF @CurrentEmployeeId <> @EmployeeId
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов WITH (UPDLOCK, HOLDLOCK)
            WHERE КодПапкиДокументов = @FolderId
            AND КодСотрудника = @CurrentEmployeeId)
        RETURN;
        UPDATE dbo.vwПапкиДокументов SET ПапкаДокументов = @Name
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        SELECT КодПапкиДокументов AS Id,
        КодСотрудника AS EmployeeId,
        Parent AS ParentId,
        ПапкаДокументов AS Name,
        L AS SortOrder
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        """;

    /// <summary>Последовательно выполняет общий сдвиг вложенного множества, сохраняя прежние триггеры INSTEAD OF INSERT, аудита и уведомлений.</summary>
    /// <remarks>
    /// A physical table lock through the authorized view protects L/R across owners, including legacy writers which do not use app locks.
    /// It is held only for this transaction, with the executor's cancellation/timeout. No other owner's names are returned.
    /// @@IDENTITY is intentional: SCOPE_IDENTITY/OUTPUT at the caller cannot identify the row inserted by the INSTEAD OF trigger.
    /// The audited trigger chain inserts no other identity row. Verify the returned row and parent before commit, never guess by name.
    /// </remarks>
    internal const string CreateSql = """
        SET NOCOUNT ON;
        SET ANSI_WARNINGS ON;
        DECLARE @CurrentEmployeeId int,
        @LockValue int,
        @NewId int;
        SELECT @CurrentEmployeeId = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        IF @CurrentEmployeeId <> @EmployeeId
        RETURN;
        SELECT @LockValue = MAX (R)
        FROM dbo.vwПапкиДокументов WITH (TABLOCKX, HOLDLOCK);
        IF @ParentId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @ParentId
            AND КодСотрудника = @CurrentEmployeeId)
        RETURN;
        INSERT dbo.vwПапкиДокументов (ПапкаДокументов, Parent) VALUES (@Name, @ParentId);
        SET @NewId = CONVERT (int, @@IDENTITY);
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @NewId
            AND КодСотрудника = @CurrentEmployeeId
            AND ((@ParentId IS NULL
                    AND Parent IS NULL)
                OR Parent = @ParentId))
        BEGIN
            RAISERROR ('Created folder identity could not be verified', 16, 1);
            RETURN;
        END;
        SELECT КодПапкиДокументов AS Id,
        КодСотрудника AS EmployeeId,
        Parent AS ParentId,
        ПапкаДокументов AS Name,
        L AS SortOrder
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @NewId
        AND КодСотрудника = @CurrentEmployeeId;
        """;

    private sealed record FolderRow(int Id, int EmployeeId, int? ParentId, string Name, int SortOrder);

    /// <summary>Сохраняет удаление принадлежностей и папок WorkFolderNode.DeleteAll от потомков к родителю одной транзакцией исполнителя.</summary>
    /// <remarks>
    /// Lock the global nested set before discovering the subtree, using the same order as creation. Capture IDs and original R
    /// so trigger shifts cannot change traversal. Reject incomplete/hidden/cross-owner descendants instead of partial deletion.
    /// Existing delete triggers/cascades retain sharing/rules/audit/notification effects; no archive document or file is deleted.
    /// Production UDP is an external trigger side effect and cannot be undone by SQL rollback. No retry is performed here.
    /// </remarks>
    internal const string DeleteSql = """
        SET NOCOUNT ON;
        DECLARE @CurrentEmployeeId int,
        @LockValue int,
        @L int,
        @R int,
        @ParentId int;
        SELECT @CurrentEmployeeId = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        IF @CurrentEmployeeId <> @EmployeeId
        RETURN;
        SELECT @LockValue = MAX (R)
        FROM dbo.vwПапкиДокументов WITH (TABLOCKX, HOLDLOCK);
        SELECT @L = L,
        @R = R,
        @ParentId = Parent
        FROM dbo.vwПапкиДокументов
        WHERE КодПапкиДокументов = @FolderId
        AND КодСотрудника = @CurrentEmployeeId;
        IF @@ROWCOUNT <> 1
        RETURN;
        DECLARE @Folders TABLE (Id int PRIMARY KEY, OriginalR int);
        INSERT @Folders
        SELECT КодПапкиДокументов,
        R
        FROM dbo.vwПапкиДокументов
        WHERE КодСотрудника = @CurrentEmployeeId
        AND L >= @L
        AND R <= @R;
        DECLARE @DeletedFolders int,
        @RemovedWorkItems int,
        @Id int;
        SELECT @DeletedFolders = COUNT (*),
        @RemovedWorkItems = 0
        FROM @Folders;
        IF @L >= @R
        OR @DeletedFolders * 2 <> @R - @L + 1
        OR EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE Parent IN (
                SELECT Id
                FROM @Folders)
            AND КодПапкиДокументов NOT IN (
                SELECT Id
                FROM @Folders))
        BEGIN
            RAISERROR ('Folder subtree is inconsistent or inaccessible', 16, 1);
            RETURN;
        END;
        DECLARE FolderDeleteCursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT Id
        FROM @Folders
        ORDER BY OriginalR;
        OPEN FolderDeleteCursor;
        FETCH NEXT
        FROM FolderDeleteCursor INTO @Id;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            DELETE dbo.vwДокументыВРаботе
            WHERE КодПапкиДокументов = @Id
            AND КодСотрудника = @CurrentEmployeeId;
            SET @RemovedWorkItems = @RemovedWorkItems + @@ROWCOUNT;
            DELETE dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @Id
            AND КодСотрудника = @CurrentEmployeeId;
            FETCH NEXT
            FROM FolderDeleteCursor INTO @Id;
        END;
        CLOSE FolderDeleteCursor;
        DEALLOCATE FolderDeleteCursor;
        IF EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов IN (
                SELECT Id
                FROM @Folders))
        BEGIN
            RAISERROR ('Folder deletion could not be verified', 16, 1);
            RETURN;
        END;
        SELECT @ParentId AS ParentId,
        @DeletedFolders AS DeletedFolders,
        @RemovedWorkItems AS RemovedWorkItems;
        """;

    private sealed record DeletionRow(int? ParentId, int DeletedFolders, int RemovedWorkItems);
}
