using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Преобразует прежние разрешённые представления рабочих папок в независимые модели просмотра, используя только сборку выполнения БД.</summary>
/// <remarks>
/// No connections, Dapper calls, writes or implicit retries here. Each executor call owns its own connection;
/// navigation reads are not a transactional snapshot. Concurrent hierarchy changes surface as a reloadable validation error.
/// Windows principal substitution/common-employee visibility remains in fn_ТекущийСотрудник and the views.
/// </remarks>
public sealed class SqlArchiveReader(IDatabaseExecutor database, IDatabaseExecutor? usersDatabase = null) : IArchiveReader
{
    /// <inheritdoc />
    public Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken) => TranslateAsync(async () =>
    {
        var employees = await (usersDatabase ?? database).QueryAsync<ArchiveEmployee>("Workspace.Employees", ArchiveSql.Employees, null, cancellationToken).ConfigureAwait(false);
        var rows = await database.QueryAsync<FolderRow>("Workspace.Folders", ArchiveSql.Folders, null, cancellationToken).ConfigureAwait(false);
        if (rows.Count > 10000) throw new InvalidDataException("Workspace exceeds the navigation capacity.");
        var counts = await database.QueryAsync<CounterRow>("Workspace.Counters", ArchiveSql.Counters, null, cancellationToken).ConfigureAwait(false);
        if (counts.Count > 10000) throw new InvalidDataException("Workspace exceeds the counter capacity.");
        return new ArchiveWorkspace(employees, rows.Select(r => new WorkFolder(new(r.EmployeeId, r.Id), r.ParentId, r.Name, r.SortOrder)).ToArray())
        { Counters = counts.Select(r => new FolderCounter(new(r.EmployeeId, r.FolderId == 0 ? null : r.FolderId), r.Total, r.Unread)).ToArray() };
    });

    /// <inheritdoc />
    public Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken) => TranslateAsync(async () =>
    {
        // Сохраняет прежний LocalObject.GetTimeDiff().Hours, включая смысл текущего смещения времени.
        int offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours;
        var rows = await database.QueryAsync<WorkDocument>("Workspace.Documents", ArchiveSql.DocumentsFor(page.Sort),
            new { folder.EmployeeId, folder.FolderId, page.Offset, EndRow = page.Offset + page.Size + 1, TimeOffsetHours = offset }, cancellationToken).ConfigureAwait(false);
        return new DocumentPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });

    /// <inheritdoc />
    public Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken) => TranslateAsync(async () =>
    {
        var rows = await database.QueryAsync<DocumentDetails>("Workspace.DocumentCard", ArchiveSql.Details,
            new { folder.EmployeeId, folder.FolderId, DocumentId = documentId }, cancellationToken).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });

    /// <summary>Переводит централизованную ошибку выполнения в контракт ошибок слоя приложения.</summary>
    private static async Task<T> TranslateAsync<T>(Func<Task<T>> operation)
    {
        try { return await operation().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new ArchiveAccessException(error.OperationId.ToString(), error.Kind == DatabaseFailureKind.Timeout); }
    }

    /// <summary>Структура только поставщика для сопоставления Dapper; не контракт представления.</summary>
    private sealed record FolderRow(int Id, int EmployeeId, int? ParentId, string Name, int SortOrder);
    private sealed record CounterRow(int EmployeeId, int FolderId, int Total, int Unread);
}
