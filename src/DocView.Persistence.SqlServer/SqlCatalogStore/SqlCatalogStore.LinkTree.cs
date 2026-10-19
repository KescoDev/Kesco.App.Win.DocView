using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная группировка MenuList по полям, типам и прямым листьям с разбиением на страницы через разрешённые представления корня и цели.</summary>
public sealed partial class SqlCatalogStore : IDocumentLinkTreeReader
{
    /// <inheritdoc />
    public Task<bool> HasDirectLinksAsync(DocumentReadContext context,int documentId,CancellationToken token)=>Translate(async()=>
    {
        var parameters=new Dictionary<string,object?>{{"Id",documentId}};var access=DocumentReadSql.For(context,parameters);
        var rows=await database.QueryAsync<bool>("Catalog.HasLinks",access.Prelude+$$"""
            SELECT CAST (CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументы d
                    WHERE d.КодДокумента = @Id
                    AND {{access.Predicate}})
                AND EXISTS (
                    SELECT 1
                    FROM dbo.vwСвязиДокументов link
                    JOIN dbo.vwДокументы target ON (link.КодДокументаОснования = @Id
                        AND target.КодДокумента = link.КодДокументаВытекающего)
                    OR (link.КодДокументаВытекающего = @Id
                        AND target.КодДокумента = link.КодДокументаОснования)) THEN 1
                ELSE 0
                END AS bit);
            """,parameters,token).ConfigureAwait(false);return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<DocumentLinkTreePage> ReadLinkTreeAsync(DocumentReadContext context,int documentId,CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent,DocumentLinkViewPreferences preferences,PageRequest page,CancellationToken token)=>Translate(async()=>
    {
        if(direction is not(CatalogLinkDirection.Bases or CatalogLinkDirection.Results)||parent?.Kind==DocumentLinkNodeKind.Document)
            throw new ArgumentException("Invalid link direction/parent.");
        var parameters=new Dictionary<string,object?>{{"Id",documentId},{"Direction",(int)direction},{"ParentKind",parent is null?-1:(int)parent.Kind},
            {"ParentId",parent?.Id},{"Threshold",preferences.TypeGroupingThreshold},{"Sort",preferences.Sort},{"Offset",page.Offset},{"EndRow",checked(page.Offset+page.Size+1)}};
        var access=DocumentReadSql.For(context,parameters);
        var rows=await database.QueryAsync<LinkNodeRow>("Catalog.LinkTree",access.Prelude+$$"""
            ;
            WITH Related AS (
                SELECT link.КодСвязиДокументов AS LinkId, link.КодПоляДокумента AS FieldId, d.КодДокумента AS DocumentId, d.КодТипаДокумента AS TypeId,
                COALESCE (type.ТипДокумента, N'') AS TypeName, COALESCE (NULLIF (d.НазваниеДокумента, N''), type.ТипДокумента,
                    N'') AS Title, COALESCE (d.НомерДокумента, N'') AS Number, d.ДатаДокумента AS DocumentDate, COALESCE (d.Описание,
                    N'') AS Description, CASE WHEN @Direction = 0 THEN link.ПорядокОснования
                ELSE link.ПорядокВытекающего
                END AS LinkOrder
                FROM dbo.vwСвязиДокументов link
                JOIN dbo.vwДокументы d ON d.КодДокумента = CASE WHEN @Direction = 0 THEN link.КодДокументаОснования
                ELSE link.КодДокументаВытекающего
                END
                LEFT
                JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
                WHERE ((@Direction = 0
                        AND link.КодДокументаВытекающего = @Id)
                    OR (@Direction = 1
                        AND link.КодДокументаОснования = @Id))
                AND EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументы d
                    WHERE d.КодДокумента = @Id
                    AND {{access.Predicate}})),
            Nodes AS (
                SELECT 0 AS Kind, field.КодПоляДокумента AS Id, CAST (NULL AS int) AS DocumentId, CASE WHEN @Direction = 0 THEN N'поле '
                ELSE COALESCE (type.ТипДокумента, N'') + N' поле '
                END + field.ПолеДокумента AS Caption, CAST (1 AS bit) AS HasChildren, 0 AS Level, field.ПорядокПоляДокумента AS SortOrder,
                CAST (NULL AS datetime) AS DocumentDate
                FROM dbo.ПоляДокументов field
                LEFT
                JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = field.КодТипаДокумента
                WHERE @ParentKind =- 1
                AND EXISTS (
                    SELECT 1
                    FROM Related r
                    WHERE r.FieldId = field.КодПоляДокумента)
                UNION ALL
                SELECT DISTINCT 1, TypeId, NULL, TypeName, CAST (1 AS bit), 1, 0, NULL
                FROM Related
                WHERE @ParentKind =- 1
                AND FieldId IS NULL
                AND (
                    SELECT COUNT (*)
                    FROM Related
                    WHERE FieldId IS NULL) >= @Threshold
                UNION ALL
                SELECT 2, LinkId, DocumentId, N'', CAST (0 AS bit), 1, LinkOrder, DocumentDate
                FROM Related
                WHERE (@ParentKind = 0
                    AND FieldId = @ParentId)
                OR (@ParentKind = 1
                    AND FieldId IS NULL
                    AND TypeId = @ParentId)
                OR (@ParentKind =- 1
                    AND FieldId IS NULL
                    AND (
                        SELECT COUNT (*)
                        FROM Related
                        WHERE FieldId IS NULL) < @Threshold)),
            Ordered AS (
                SELECT *, ROW_NUMBER () OVER (
                    ORDER BY Level, CASE WHEN @ParentKind = 1
                    AND @Sort = 1 THEN DocumentDate
                    END ASC, CASE WHEN @ParentKind = 1
                    AND @Sort = 2 THEN DocumentDate
                    END DESC, CASE WHEN @ParentKind <> 1
                    OR @Sort = 0 THEN SortOrder
                    ELSE 0
                    END, CASE WHEN Kind = 1 THEN Caption
                    END, Id) AS RowNumber
                FROM Nodes)
            SELECT o.Kind,
            o.Id,
            o.DocumentId,
            o.Caption,
            o.HasChildren,
            r.Title,
            r.TypeName,
            r.Number,
            r.DocumentDate,
            r.Description
            FROM Ordered o
            LEFT
            JOIN Related r ON o.Kind = 2
            AND r.LinkId = o.Id
            WHERE o.RowNumber > @Offset
            AND o.RowNumber <= @EndRow
            ORDER BY o.RowNumber;
            """,parameters,token).ConfigureAwait(false);
        return new DocumentLinkTreePage(rows.Take(page.Size).Select(x=>new DocumentLinkTreeItem(new((DocumentLinkNodeKind)x.Kind,x.Id),x.Caption,x.DocumentId,x.HasChildren)
            {Document=x.DocumentId is {} id?new(id,x.Title??"",x.TypeName??"",x.Number??"",x.DocumentDate,x.Description??""):null}).ToArray(),rows.Count>page.Size);
    });
    private sealed record LinkNodeRow(int Kind,int Id,int? DocumentId,string Caption,bool HasChildren,string? Title,string? TypeName,string? Number,DateTime? DocumentDate,string? Description);
}
