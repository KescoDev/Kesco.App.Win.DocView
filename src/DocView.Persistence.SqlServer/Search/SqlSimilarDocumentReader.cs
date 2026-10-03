using System.Collections.Immutable;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 paged SimilarDocs replacement preserving source predicates with DIV-070/074 safety corrections.</summary>
/// <remarks>References sp_ПохожиеДокументы's hierarchy/mode/NULL-date and person-set AND semantics without changing
/// that procedure/schema. Only vwДокументы matches are projected. Existing fn_ReplaceRusLat normalizes a Unicode
/// search copy before varchar mapping, avoiding loss of supported European characters; unrepresentable keys match
/// nothing. IDs use bounded XML, never concatenated SQL/legacy nvarchar(100) CSV. DataAccess owns resources.</remarks>
public sealed class SqlSimilarDocumentReader(IDatabaseExecutor database) : ISimilarDocumentReader
{
    /// <inheritdoc />
    public async Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token)
    {
        if (query.TypeId <= 0 || query.Number is null || query.Number.Length > 50 || query.PersonIds.IsDefault ||
            query.PersonIds.Length is < 1 or > 1024 || query.PersonIds.Any(x => x <= 0) || query.PersonIds.Distinct().Count() != query.PersonIds.Length ||
            !Enum.IsDefined(query.Mode) || page.Size > 100) throw new ArgumentException("Invalid similarity query.");
        var values = SqlDocumentPropertyStore.Parameters(query.Origin, query.CurrentDocumentId, out var prelude, out var filter);
        values["SimilarType"] = query.TypeId; values["SimilarNumber"] = query.Number; values["SimilarDate"] = query.Date?.ToDateTime(TimeOnly.MinValue);
        values["SimilarPersons"] = new XElement("Persons", query.PersonIds.Select(x => new XElement("P", new XAttribute("Id", x)))).ToString(SaveOptions.DisableFormatting);
        values["SimilarMode"] = query.Mode switch { SimilarDocumentMode.PersonsAndDate => 0, SimilarDocumentMode.Date => 1, _ => (int?)null };
        values["SimilarOffset"] = page.Offset; values["SimilarEnd"] = checked(page.Offset + page.Size + 1);
        var rows = await database.QueryAsync<Row>("Properties.Similar", DocumentPropertySql.Actor + prelude + $"""
            IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;
            """ + Sql, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var found = rows.Where(x => x.DocumentId > 0).ToArray();
        return new(found.Take(page.Size).Select(x => new SimilarDocument(x.DocumentId, x.TypeId, x.Name, x.TypeName, x.Number,
            x.Date is { } date ? DateOnly.FromDateTime(date) : null, x.Description, x.HasElectronicData)).ToImmutableArray(), found.Length > page.Size);
    }

    private const string Sql = """
        DECLARE @PersonXml xml=CONVERT(xml,@SimilarPersons);
        DECLARE @People table(Id int PRIMARY KEY);
        INSERT @People SELECT p.value('@Id','int') FROM @PersonXml.nodes('/Persons/P') n(p);
        IF EXISTS(SELECT 1 FROM @People p WHERE NOT EXISTS(SELECT 1 FROM Справочники.dbo.vwЛица visible WHERE visible.КодЛица=p.Id)
          AND NOT EXISTS(SELECT 1 FROM dbo.ЛицаДокументов original WHERE original.КодДокумента=@DocumentId AND original.КодЛица=p.Id)) RETURN;
        DECLARE @Mode tinyint,@Parent int,@L int,@R int,@Language char(2);
        SELECT @Mode=CASE УсловиеПохожести WHEN 2 THEN ISNULL(@SimilarMode,2) WHEN 1 THEN ISNULL(SIGN(@SimilarMode),1) ELSE 0 END,
          @Parent=Parent,@L=L,@R=R FROM dbo.ТипыДокументов WHERE КодТипаДокумента=@SimilarType;
        IF @Parent IS NOT NULL SELECT @L=L,@R=R FROM dbo.ТипыДокументов WHERE КодТипаДокумента=@Parent AND ТипДокумента IS NULL;
        SELECT @Language=Язык FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=@PropertyActor;
        DECLARE @Normalized nvarchar(max)=Инвентаризация.dbo.fn_ReplaceRusLat(LTRIM(RTRIM(@SimilarNumber)));
        DECLARE @NumberKey table(Value varchar(50) COLLATE Cyrillic_General_CI_AS);
        INSERT @NumberKey VALUES(CONVERT(varchar(50),@Normalized COLLATE Cyrillic_General_CI_AS));
        DECLARE @Representable bit=CASE WHEN EXISTS(SELECT 1 FROM @NumberKey WHERE
          CONVERT(varbinary(max),CONVERT(nvarchar(max),Value))=CONVERT(varbinary(max),@Normalized)) THEN 1 ELSE 0 END;
        ;WITH Matches AS(
          SELECT d.КодДокумента AS DocumentId,d.КодТипаДокумента AS TypeId,d.НазваниеДокумента AS Name,
            COALESCE(CASE WHEN @Language='ru' THEN t.ТипДокумента ELSE t.TypeDoc END,'') AS TypeName,
            d.НомерДокумента AS Number,d.ДатаДокумента AS [Date],d.Описание AS Description,
            CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.ДокументыДанные data WHERE data.КодДокумента=d.КодДокумента) THEN 1 ELSE 0 END) AS HasElectronicData,
            ROW_NUMBER() OVER(ORDER BY d.КодДокумента) AS RowNumber
          FROM dbo.vwДокументы d JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=d.КодТипаДокумента
          WHERE t.ТипДокумента IS NOT NULL AND d.КодДокумента<>@DocumentId
            AND ((t.L>=@L AND t.R<=@R) OR (t.L<=@L AND t.R>=@R))
            AND (@Mode>1 OR d.ДатаДокумента=@SimilarDate OR @SimilarDate IS NULL OR
              d.ДатаДокумента IS NULL AND d.Изменено>ISNULL(DATEADD(month,-3,@SimilarDate),'19000101'))
            AND ((@SimilarNumber NOT LIKE '%[0-9]%' AND d.НомерInt IS NULL AND @Mode=0) OR
              (@SimilarNumber LIKE '%[0-9]%' AND @Representable=1 AND d.НомерДокументаRL=(SELECT Value FROM @NumberKey)))
            AND (@Mode<>0 OR NOT(EXISTS(SELECT 1 FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=d.КодДокумента AND p.КодЛица NOT IN(SELECT Id FROM @People))
              AND EXISTS(SELECT Id FROM @People WHERE Id NOT IN(SELECT КодЛица FROM dbo.ЛицаДокументов WHERE КодДокумента=d.КодДокумента))))
        )
        SELECT ISNULL(m.DocumentId,0) AS DocumentId,ISNULL(m.TypeId,0) AS TypeId,ISNULL(m.Name,'') AS Name,
          ISNULL(m.TypeName,'') AS TypeName,ISNULL(m.Number,'') AS Number,m.[Date],ISNULL(m.Description,'') AS Description,
          ISNULL(m.HasElectronicData,0) AS HasElectronicData
        FROM(SELECT 1 AS Anchor) a LEFT JOIN Matches m ON m.RowNumber>@SimilarOffset AND m.RowNumber<=@SimilarEnd ORDER BY m.RowNumber;
        """;

    private sealed record Row(int DocumentId, int TypeId, string Name, string TypeName, string Number, DateTime? Date, string Description, bool HasElectronicData);
}
