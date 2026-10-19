using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Сохраняет приоритет квитанций sp_Сообщения, язык и правила личных сообщений, наблюдателей и замещения.</summary>
/// <remarks>Uses SQL 2008 R2 table variables/ROW_NUMBER. The existing procedure materializes all messages server-side;
/// only a bounded page crosses DataAccess. Each call owns no connections and performs no persistent writes.
/// Access is rechecked before invoking the procedure, which itself does not check document visibility.</remarks>
public sealed class SqlMessageReader(IDatabaseExecutor database) : IMessageReader
{
    /// <inheritdoc />
    public Task<MessagePage?> ReadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken)
        => ReadInContextAsync(new WorkDocumentContext(folder),documentId,page,cancellationToken);

    /// <inheritdoc />
    public async Task<MessagePage?> ReadInContextAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken cancellationToken)
    {
        var parameters=new Dictionary<string,object?> { ["DocumentId"]=documentId,["Offset"]=page.Offset,["EndRow"]=page.Offset+page.Size+1,
            ["TimeOffsetHours"]=TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours };
        string guard;
        switch(context)
        {
            case SharedDocumentContext shared:
                parameters["SharedOwner"]=shared.Folder.OwnerId;parameters["SharedFolder"]=shared.Folder.FolderId;
                guard=SharedFolderSql.Actor(false)+$$"""
                    IF NOT EXISTS (
                        SELECT 1
                        FROM dbo.vwДокументы d
                        WHERE d.КодДокумента = @DocumentId
                        AND {{SharedFolderSql.MembershipFilter}})
                    RETURN;
                    """;break;
            case WorkDocumentContext work:
                parameters["EmployeeId"]=work.Folder.EmployeeId;parameters["FolderId"]=work.Folder.FolderId;guard=WorkGuard;break;
            case CatalogDocumentContext catalog:
                if(!catalog.Preferences.Accepts(catalog.Path))throw new ArgumentException("Invalid catalog context.");
                foreach(var entry in CatalogSql.Parameters(catalog.Path,catalog.Preferences,page))parameters[entry.Key]=entry.Value;
                guard=CatalogSql.ReadGuard+CatalogSql.Dates+$$"""
                    IF NOT EXISTS (
                        SELECT 1
                        FROM dbo.vwДокументы d
                        WHERE d.КодДокумента = @DocumentId
                        AND {{CatalogSql.DocumentFilter}})
                    RETURN;
                    """;break;
            case DocumentNodeContext node:
                DocumentNodeSql.Parameters(node,parameters);guard=$$"""
                    IF NOT EXISTS (
                        SELECT 1
                        FROM dbo.vwДокументы d
                        WHERE d.КодДокумента = @DocumentId
                        AND {{DocumentNodeSql.Filter}})
                    RETURN;
                    """;break;
            case SearchResultsContext search:
                var scope=SearchResultsSql.For(search,parameters);
                guard=scope.Prelude+$$"""
                    IF NOT EXISTS (
                        SELECT 1
                        FROM dbo.vwДокументы d
                        WHERE d.КодДокумента = @DocumentId
                        AND {{scope.Predicate}})
                    RETURN;
                    """;break;
            default:throw new ArgumentException("Unknown document context.",nameof(context));
        }
        try
        {
            var rows = await database.QueryAsync<Row>("Messages.Read", guard+MessageSql, parameters, cancellationToken).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            var messages = rows.Where(r => r.Id.HasValue).Select(r => new DocumentMessage(r.Id!.Value, r.Body!, r.SentAt!.Value,
                r.SenderId!.Value, r.Sender ?? "", r.Recipients ?? "", r.IsRead!.Value)).ToArray();
            return new(messages.Take(page.Size).ToArray(), messages.Length > page.Size);
        }
        catch (DatabaseFailureException error) { throw new ArchiveAccessException(error.OperationId.ToString(), error.Kind == DatabaseFailureKind.Timeout); }
    }

    // A sentinel row distinguishes an authorized empty page from an inaccessible work context.
    private sealed record Row(int? Id, string? Body, DateTime? SentAt, int? SenderId, string? Sender, string? Recipients, bool? IsRead);
    private const string WorkGuard = """
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы d
            JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента = d.КодДокумента
            WHERE d.КодДокумента = @DocumentId
            AND w.КодСотрудника = @EmployeeId
            AND ((@FolderId IS NULL
                    AND w.КодПапкиДокументов IS NULL)
                OR w.КодПапкиДокументов = @FolderId))
        RETURN;
        """;
    private const string MessageSql = """
        DECLARE @Messages table (Id int, Body nvarchar (1000), SentAt datetime, SenderId int, Sender varchar (55), Recipients varchar (500),
            ReadAt datetime);
        INSERT @Messages
        EXEC dbo.sp_Сообщения @DocumentId;
        SELECT p.Id,
        p.Body,
        DATEADD (hour, @TimeOffsetHours, p.SentAt) AS SentAt,
        p.SenderId,
        p.Sender,
        p.Recipients,
        CAST (CASE WHEN p.Id IS NULL THEN NULL WHEN p.ReadAt IS NULL THEN 0
            ELSE 1
            END AS bit) AS IsRead
        FROM (
            SELECT 1 AS Authorized) a
        OUTER APPLY (
            SELECT *
            FROM (
                SELECT *, ROW_NUMBER () OVER (
                    ORDER BY SentAt DESC, Id DESC) AS RowNumber
                FROM @Messages) numbered
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow) p
        ORDER BY p.RowNumber;
        """;
}
