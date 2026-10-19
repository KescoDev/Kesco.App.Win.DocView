using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>DocGrid's person-folder menu over original document/person links and authorized source contexts.</summary>
public sealed partial class SqlCatalogStore : IDocumentPeopleReader
{
    /// <inheritdoc />
    public Task<LookupPage> ReadDocumentPeopleAsync(DocumentReadContext context,int documentId,PageRequest page,CancellationToken token)=>Translate(async()=>
    {
        var parameters=new Dictionary<string,object?>{{"Id",documentId},{"Offset",page.Offset},{"EndRow",checked(page.Offset+page.Size+1)}};
        string guard="",filter;
        switch(context)
        {
            case SharedDocumentContext shared:
                parameters["SharedOwner"]=shared.Folder.OwnerId;parameters["SharedFolder"]=shared.Folder.FolderId;
                guard=SharedFolderSql.Actor(false);filter=SharedFolderSql.MembershipFilter;break;
            case WorkDocumentContext work:
                parameters["Employee"]=work.Folder.EmployeeId;parameters["Folder"]=work.Folder.FolderId;
                filter="EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе work WHERE work.КодДокумента=d.КодДокумента AND work.КодСотрудника=@Employee AND ((@Folder IS NULL AND work.КодПапкиДокументов IS NULL) OR work.КодПапкиДокументов=@Folder))";break;
            case CatalogDocumentContext catalog:
                if(!catalog.Preferences.Accepts(catalog.Path))throw new ArgumentException("Invalid catalog context.");
                foreach(var item in CatalogSql.Parameters(catalog.Path,catalog.Preferences))parameters[item.Key]=item.Value;
                guard=CatalogSql.ReadGuard+CatalogSql.Dates;filter=CatalogSql.DocumentFilter;break;
            case DocumentNodeContext node:
                DocumentNodeSql.Parameters(node,parameters);
                filter=DocumentNodeSql.Filter;break;
            case SearchResultsContext search:
                (guard,filter)=SearchResultsSql.For(search,parameters);break;
            default:throw new ArgumentException("Unknown document read context.");
        }
        var rows=await database.QueryAsync<LookupEntry>("Catalog.DocumentPeople",guard+$$"""
            ;
            WITH People AS (
                SELECT DISTINCT person.КодЛица AS Id, person.Кличка AS Caption
                FROM dbo.vwЛицаДокументов linked
                JOIN Справочники.dbo.vwЛица person ON person.КодЛица = linked.КодЛица
                WHERE linked.КодДокумента = @Id
                AND EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументы d
                    WHERE d.КодДокумента = @Id
                    AND {{filter}})),
            Ordered AS (
                SELECT Id, Caption, ROW_NUMBER () OVER (
                    ORDER BY Caption, Id) AS RowNumber
                FROM People)
            SELECT Id,
            Caption
            FROM Ordered
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow
            ORDER BY RowNumber;
            """,parameters,token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(),rows.Count>page.Size);
    });
}
