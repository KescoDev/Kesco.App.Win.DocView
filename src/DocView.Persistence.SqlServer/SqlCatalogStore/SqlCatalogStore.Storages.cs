using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Дерево хранилищ только для чтения из той же таблицы и связи Parent, что исходный DTree, без FullLoad.</summary>
/// <remarks>SQL2008R2-compatible recursive route lookup is limited to 128 nodes; cycles and orphans fail rather
/// than becoming roots. L/ID supplies stable sibling order. DataAccess owns connections, errors and cancellation.</remarks>
public sealed partial class SqlCatalogStore : IStorageLookupReader
{
    private const string StorageColumns = """
        storage.КодХранилища AS Id,storage.Parent AS ParentId,storage.Хранилище AS Caption,
        CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dbo.Хранилища child WHERE child.Parent=storage.КодХранилища AND child.КодХранилища>0) THEN 1 ELSE 0 END) AS HasChildren
        """;
    /// <inheritdoc />
    public Task<StorageDirectoryPage> ReadStorageChildrenAsync(int? parentId, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<StorageDirectoryEntry>("Catalog.StorageChildren", TypeLanguage +
            ";WITH Children AS (SELECT " + StorageColumns + """
                ,ROW_NUMBER() OVER(ORDER BY storage.L,storage.КодХранилища) AS RowNumber
                FROM dbo.Хранилища storage WHERE storage.КодХранилища>0
                    AND (storage.Parent=@ParentId OR @ParentId IS NULL AND storage.Parent IS NULL)
            ) SELECT Id,ParentId,Caption,HasChildren FROM Children
              WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;
            """, new { ParentId = parentId, page.Offset, EndRow = page.Offset + page.Size + 1 }, token).ConfigureAwait(false);
        return new StorageDirectoryPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<IReadOnlyList<StorageDirectoryRouteStep>> ReadStorageRouteAsync(int id, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<StorageRouteRow>("Catalog.StorageRoute", TypeLanguage +
            """
                ;
                WITH Ancestors AS (
                    SELECT КодХранилища AS Id, Parent, 0 AS Depth
                    FROM dbo.Хранилища
                    WHERE КодХранилища = @Id
                    AND КодХранилища > 0 
                """ +
            "UNION ALL SELECT parent.КодХранилища,parent.Parent,child.Depth+1 FROM Ancestors child JOIN dbo.Хранилища parent ON parent.КодХранилища=child.Parent WHERE parent.КодХранилища>0)," +
            "Siblings AS (SELECT КодХранилища AS Id,ROW_NUMBER() OVER(PARTITION BY Parent ORDER BY L,КодХранилища) AS Position FROM dbo.Хранилища WHERE КодХранилища>0) SELECT " + StorageColumns + """
                ,CONVERT(int,((siblings.Position-1)/100)*100) AS SiblingOffset
                FROM Ancestors route JOIN dbo.Хранилища storage ON storage.КодХранилища=route.Id
                JOIN Siblings siblings ON siblings.Id=route.Id ORDER BY route.Depth DESC OPTION(MAXRECURSION 128);
            """, new { Id = id }, token).ConfigureAwait(false);
        if (rows.Count > 128 || rows.Count > 0 && rows[0].ParentId is not null)
            throw new InvalidDataException("Invalid storage hierarchy.");
        return (IReadOnlyList<StorageDirectoryRouteStep>)rows.Select(x => new StorageDirectoryRouteStep(new(x.Id, x.ParentId, x.Caption, x.HasChildren), x.SiblingOffset)).ToArray();
    });
    private sealed record StorageRouteRow(int Id, int? ParentId, string Caption, bool HasChildren, int SiblingOffset);
}
