using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Каталог основных изображений только для чтения для архивов, физически размещённых на текущем стенде Windows.</summary>
/// <remarks>
/// Preserves authorized views, folder membership and one-based stored rotations. Does not call legacy
/// local-server discovery, which requires missing master procedures and starts replication. Remote archive
/// discovery/replication remains a separate unimplemented production adapter, never silently simulated.
/// </remarks>
public sealed class SqlStandImageCatalog(IDatabaseExecutor database, string machineName) : IDocumentImageCatalog
{
    public async Task<IReadOnlyDictionary<int,int>> ReadMainImageRotationsAsync(DocumentReadContext context,DocumentImage image,CancellationToken token)
    {
        var content = new SqlDocumentContentReader(database,machineName);
        var snapshot = await content.ReadAsync(context,image.DocumentId,token).ConfigureAwait(false);
        var metadata = snapshot?.Images.SingleOrDefault(x=>x.ImageId==image.ImageId);
        if(metadata is null || snapshot!.MainImageId!=image.ImageId || metadata.Pages!=image.DeclaredPages || metadata.Format!=image.Format)
            throw new DocumentContentException("Main image changed during load.");
        return await content.ReadImageRotationsAsync(context,metadata,token).ConfigureAwait(false);
    }
    /// <inheritdoc />
    public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken cancellationToken)
        => FindMainImageInContextAsync(new WorkDocumentContext(folder), documentId, pageIndex, cancellationToken);

    /// <inheritdoc />
    public async Task<DocumentImage?> FindMainImageInContextAsync(DocumentReadContext context, int documentId, int pageIndex, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string,object?> { ["DocumentId"]=documentId, ["PageNumber"]=checked(pageIndex+1), ["MachineName"]=machineName };
        string guard, filter;
        switch(context)
        {
            case SharedDocumentContext shared:
                parameters["SharedOwner"]=shared.Folder.OwnerId;parameters["SharedFolder"]=shared.Folder.FolderId;
                guard=SharedFolderSql.Actor(false);filter=SharedFolderSql.MembershipFilter;break;
            case WorkDocumentContext work:
                parameters["EmployeeId"]=work.Folder.EmployeeId;parameters["FolderId"]=work.Folder.FolderId;
                guard="";filter="""
                    EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w WHERE w.КодДокумента=d.КодДокумента AND w.КодСотрудника=@EmployeeId
                    AND ((@FolderId IS NULL AND w.КодПапкиДокументов IS NULL) OR w.КодПапкиДокументов=@FolderId))
                    """;break;
            case CatalogDocumentContext catalog:
                if(!catalog.Preferences.Accepts(catalog.Path))throw new ArgumentException("Invalid catalog context.");
                foreach(var entry in CatalogSql.Parameters(catalog.Path,catalog.Preferences))parameters[entry.Key]=entry.Value;
                guard=CatalogSql.ReadGuard+CatalogSql.Dates;filter=CatalogSql.DocumentFilter;break;
            case DocumentNodeContext node:
                DocumentNodeSql.Parameters(node,parameters);guard="";filter=DocumentNodeSql.Filter;break;
            case SearchResultsContext search:
                (guard,filter)=SearchResultsSql.For(search,parameters);break;
            default:throw new ArgumentException("Unknown document context.",nameof(context));
        }
        string sql = guard+$$"""
            SELECT TOP (17) i.КодИзображенияДокумента AS ImageId,
            i.КодДокумента AS DocumentId,
            RTRIM (i.ТипИзображения) AS Format,
            i.Страниц AS DeclaredPages,
            a.ЛокальныйПуть AS ArchiveRoot,
            ISNULL (r.УголПоворота, 0) AS Rotation
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.vwИзображенияДокументов i ON i.КодИзображенияДокумента = d.КодИзображенияДокументаОсновного
            AND i.КодДокумента = d.КодДокумента
            INNER
            JOIN dbo.АрхивыИзображений_ИзображенияДокументов c ON c.КодИзображенияДокумента = i.КодИзображенияДокумента
            INNER
            JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений = c.КодАрхиваИзображений
            AND a.Сервер = @MachineName
            LEFT
            JOIN dbo.vwИзображенияДокументовСтраницы r ON r.КодИзображенияДокумента = i.КодИзображенияДокумента
            AND r.НомерСтраницы = @PageNumber
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}})
            ORDER BY a.КодАрхиваИзображений;
            """;
        try
        {
            var rows = await database.QueryAsync<ImageRow>("Preview.MainImage", sql,
                parameters, cancellationToken).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count > 16 || rows.Any(r => r.ImageId != rows[0].ImageId || r.Rotation != rows[0].Rotation) || rows[0].Rotation is not (0 or 90 or 180 or 270))
                throw new InvalidDataException("Invalid image locations or rotation.");
            var first = rows[0];
            return new(first.ImageId, first.DocumentId, first.Format, first.DeclaredPages, rows.Select(r => r.ArchiveRoot).Distinct().ToArray(), first.Rotation / 90);
        }
        catch (DatabaseFailureException error) { throw new ArchiveAccessException(error.OperationId.ToString(), error.Kind == DatabaseFailureKind.Timeout); }
    }

    private sealed record ImageRow(int ImageId, int DocumentId, string Format, int DeclaredPages, string ArchiveRoot, int Rotation);
}
