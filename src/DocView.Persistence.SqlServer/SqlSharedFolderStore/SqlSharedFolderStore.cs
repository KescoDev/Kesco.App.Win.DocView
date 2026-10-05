using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>B05.04 SQL implementation through the separate execution assembly; never grants document rights or impersonates an owner.</summary>
/// <remarks>Read shared authority is distinct from fn-current work authority. Membership writes retain their
/// existing separate transactional adapter; owner grant commands use explicitly supplied original autocommit
/// execution, individual receipts and partial-prefix reporting. Read-only owner checks are not atomic CAS.
/// SQL2008R2 syntax; connections/readers/transactions belong to DataAccess. No automatic write retry.</remarks>
public sealed partial class SqlSharedFolderStore(ITransactionalDatabaseExecutor database,
    INonTransactionalDatabaseExecutor grantDatabase) : ISharedFolderStore, ISharedGrantStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token) => TranslateAsync(async () =>
    {
        var rows = await database.QueryAsync<FolderRow>("Shared.Folders", SharedFolderSql.Folders, null, token).ConfigureAwait(false);
        return (IReadOnlyList<SharedFolder>)rows.Select(x => new SharedFolder(new(x.OwnerId, x.Id), x.ParentId, x.Name, x.OwnerName, x.SortOrder, (SharedFolderAccess)x.Access)).ToArray();
    });
    /// <inheritdoc />
    public Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token) => TranslateAsync(async () =>
    {
        var rows = await database.QueryAsync<WorkDocument>("Shared.Documents", SharedFolderSql.Documents(page.Sort),
            new { SharedOwner = folder.OwnerId, SharedFolder = folder.FolderId, page.Offset, EndRow = page.Offset + page.Size + 1, TimeOffsetHours = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null; var visible = rows.Where(x => x.WorkItemId > 0).ToArray(); return new DocumentPage(visible.Take(page.Size).ToArray(), visible.Length > page.Size);
    });
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token) => TranslateAsync(async () =>
    {
        var rows = await database.QueryAsync<DocumentDetails>("Shared.Card", SharedFolderSql.Details,
            new { SharedOwner = folder.OwnerId, SharedFolder = folder.FolderId, DocumentId = documentId }, token).ConfigureAwait(false); return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<WorkBatchReceipt?> ChangeMembershipsAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token) => TranslateAsync(async () =>
    {
        var xml = new XElement("Changes", changes.Select(x => new XElement("C", new XAttribute("DocumentId", x.DocumentId), new XAttribute("Present", x.Present ? 1 : 0)))).ToString(SaveOptions.DisableFormatting);
        var rows = await database.WriteAsync<ChangeRow>("Shared.Membership", SharedFolderSql.MembershipWrite,
            new { SharedOwner = folder.OwnerId, SharedFolder = folder.FolderId, ChangesXml = xml }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null; var actual = rows.Where(x => x.DocumentId > 0).Select(x => new WorkMembershipChange(x.DocumentId, folder.Membership, x.Present)).ToArray();
        return new WorkBatchReceipt(actual.Count(x => x.Present), actual.Count(x => !x.Present), 0) { Changes = actual };
    });
    /// <summary>Sanitizes centralized dependency failures; other contract defects remain visible to application diagnostics by type only.</summary>
    private static async Task<T> TranslateAsync<T>(Func<Task<T>> operation)
    { try { return await operation().ConfigureAwait(false); } catch (DatabaseFailureException error) { throw new SharedFolderException(error.OperationId.ToString()); } }
    private sealed record FolderRow(int Id, int OwnerId, int? ParentId, string Name, string OwnerName, int SortOrder, byte Access);
    private sealed record ChangeRow(int DocumentId, bool Present);
}
