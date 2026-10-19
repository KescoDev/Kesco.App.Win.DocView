using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Справочник SelectTypeDialog только для чтения с сохранением правил прямого Parent и синонимов безымянного родителя DocTypeDALC.</summary>
/// <remarks>No catalog organization/date/document predicate. DataAccess owns connections/deadlines/errors.
/// ROW_NUMBER, CASE and fixed predicates work on SQL2008R2; the SQL2022 stand is separately tested.</remarks>
public sealed partial class SqlCatalogStore : ITypeLookupReader
{
    private const string TypeLanguage="""
        DECLARE @Language char (2) = (
            SELECT Язык
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ());
        IF @Language IS NULL
        RETURN;
        """;
    private const string NamedTypes="""
        SELECT type.КодТипаДокумента AS Id,
        CASE WHEN @Language = 'ru' THEN type.ТипДокумента
        ELSE type.TypeDoc
        END AS Caption
        FROM dbo.ТипыДокументов type
        """;
    /// <inheritdoc />
    public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section,int? parentId,string text,PageRequest page,CancellationToken token)=>Translate(async()=>
    {
        string predicate=section switch
        {
            DocumentTypeLookupSection.All=>"1=1",
            DocumentTypeLookupSection.Children=>"type.Parent=@ParentId",
            DocumentTypeLookupSection.Similar=>"type.Parent=(SELECT parent.КодТипаДокумента FROM dbo.ТипыДокументов child JOIN dbo.ТипыДокументов parent ON parent.КодТипаДокумента=child.Parent WHERE child.КодТипаДокумента=@ParentId AND parent.ТипДокумента IS NULL) AND type.КодТипаДокумента<>@ParentId",
            _=>throw new ArgumentOutOfRangeException(nameof(section))
        };
        string pattern="%"+text.Replace("~","~~").Replace("%","~%").Replace("_","~_").Replace("[","~[").Replace("]","~]")+"%";
        var rows=await database.QueryAsync<LookupEntry>("Catalog.TypeLookup",TypeLanguage+";WITH Types AS ("+NamedTypes+" WHERE "+predicate+
            "),Ordered AS (SELECT Id,Caption,ROW_NUMBER() OVER(ORDER BY Caption,Id) AS RowNumber FROM Types WHERE Caption<>N'' AND Caption LIKE @Pattern ESCAPE N'~') SELECT Id,Caption FROM Ordered WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;",
            new{ParentId=parentId,Pattern=pattern,page.Offset,EndRow=page.Offset+page.Size+1},token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(),rows.Count>page.Size);
    });
    /// <inheritdoc />
    public Task<int?> LocateTypeLookupAsync(int typeId,CancellationToken token)=>Translate(async()=>
    {
        var rows=await database.QueryAsync<TypeOffset>("Catalog.LocateType",TypeLanguage+";WITH Types AS ("+NamedTypes+
            "),Ordered AS (SELECT Id,ROW_NUMBER() OVER(ORDER BY Caption,Id) AS RowNumber FROM Types WHERE Caption<>N'') SELECT CONVERT(int,((RowNumber-1)/100)*100) AS Position FROM Ordered WHERE Id=@Id;",new{Id=typeId},token).ConfigureAwait(false);
        return rows.SingleOrDefault()?.Position;
    });
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids,CancellationToken token)=>Translate(async()=>
    {
        if(ids.Count==0)return Array.Empty<LookupEntry>();
        if(ids.Count>100||ids.Any(x=>x<=0)||ids.Distinct().Count()!=ids.Count)throw new ArgumentException("Invalid type identity page.");
        return await database.QueryAsync<LookupEntry>("Catalog.TypeNames",TypeLanguage+"""
            SELECT type.КодТипаДокумента AS Id,
            COALESCE (NULLIF (CASE WHEN @Language = 'ru' THEN type.ТипДокумента
                    ELSE type.TypeDoc
                    END, N''), dbo.fn_СинонимыТиповДокументов (type.КодТипаДокумента, @Language)) AS Caption
            FROM dbo.ТипыДокументов type
            WHERE type.КодТипаДокумента IN @Ids
            AND COALESCE (NULLIF (CASE WHEN @Language = 'ru' THEN type.ТипДокумента
                    ELSE type.TypeDoc
                    END, N''), dbo.fn_СинонимыТиповДокументов (type.КодТипаДокумента, @Language)) <> N'';
            """,new{Ids=ids.ToArray()},token).ConfigureAwait(false);
    });
    private sealed record TypeOffset(int Position);
    /// <inheritdoc />
    public Task<bool> HasTypeChildrenAsync(int typeId,CancellationToken token)=>Translate(async()=>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId);
        var rows=await database.QueryAsync<bool>("Catalog.TypeHasChildren",TypeLanguage+"""
            SELECT CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.ТипыДокументов
                    WHERE Parent = @Id) THEN 1
                ELSE 0
                END);
            """,new{Id=typeId},token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });
}
