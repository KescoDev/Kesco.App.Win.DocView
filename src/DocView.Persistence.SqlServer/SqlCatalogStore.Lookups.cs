using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Bounded picker reads; lists never imply authorization to apply a stamp or mutate a document.</summary>
public sealed partial class SqlCatalogStore
{
    /// <inheritdoc />
    public Task<LookupPage> ReadLookupAsync(LookupKind kind,string text,PageRequest page,CancellationToken token)=>Translate(async()=>
    {
        string source=kind switch
        {
            LookupKind.CurrentOrganization=>"SELECT ISNULL(КодЛица,0) AS Id,Кличка AS Caption FROM Справочники.dbo.vwЛицаХолдингаСотрудника",
            LookupKind.DocumentType=>"SELECT КодТипаДокумента AS Id,COALESCE(CASE WHEN @Language='en' THEN TypeDoc ELSE ТипДокумента END,dbo.fn_СинонимыТиповДокументов(КодТипаДокумента,@Language)) AS Caption FROM dbo.ТипыДокументов",
            LookupKind.Person=>"SELECT КодЛица AS Id,Кличка AS Caption FROM Справочники.dbo.vwЛица",
            LookupKind.Employee=>"SELECT КодСотрудника AS Id,CASE WHEN @Language='ru' THEN Сотрудник ELSE Employee END AS Caption FROM Инвентаризация.dbo.Сотрудники WHERE Состояние<3 AND AccountDisabled IS NOT NULL",
            LookupKind.Storage=>"SELECT КодХранилища AS Id,Хранилище AS Caption FROM dbo.Хранилища",
            LookupKind.PrintedForm=>"SELECT КодПечатнойФормы AS Id,CASE WHEN @Language='ru' THEN ПечатнаяФорма ELSE ПечатнаяФормаLat END AS Caption FROM dbo.ПечатныеФормы WHERE КодПечатнойФормы>0",
            LookupKind.Stamp=>"SELECT КодШтампа AS Id,CASE WHEN @Language='ru' THEN Штамп ELSE ШтампEN END AS Caption FROM dbo.Штампы WHERE Удален=0",
            LookupKind.Territory=>"SELECT КодТерритории AS Id,Территория AS Caption FROM Инвентаризация.dbo.Территории",
            LookupKind.OrganizationForm=>"SELECT КодОргПравФормы AS Id,ОргПравФорма AS Caption FROM Справочники.dbo.ОргПравФормы",
            LookupKind.PersonTheme=>"SELECT КодТемыЛица AS Id,ТемаЛица AS Caption FROM Справочники.dbo.vwТемыЛиц",
            LookupKind.BusinessProject=>"SELECT КодБизнесПроекта AS Id,БизнесПроект AS Caption FROM Справочники.dbo.БизнесПроекты WHERE Закрыт=0",
            LookupKind.FinancialType=>"SELECT КодТипаТранзакции AS Id,CASE WHEN @Language='ru' THEN ТипТранзакции ELSE ТипТранзакцииEN END AS Caption FROM dbo.ТипыТранзакций",
            // The external accounting name catalog is absent on the stand. Actual authorized document IDs are displayed explicitly.
            LookupKind.Accounting=>"SELECT DISTINCT posted.КодБухгалтерии AS Id,N'Код бухгалтерии '+CONVERT(nvarchar(11),posted.КодБухгалтерии) AS Caption FROM (SELECT КодДокумента,КодБухгалтерии FROM dbo.БухПараметрыДокумента UNION SELECT КодДокумента,КодБухгалтерии FROM dbo.БухПараметрыДоговоров) posted JOIN dbo.vwДокументы d ON d.КодДокумента=posted.КодДокумента WHERE posted.КодБухгалтерии>0",
            _=>throw new ArgumentOutOfRangeException(nameof(kind))
        };
        string pattern="%"+text.Replace("~","~~").Replace("%","~%").Replace("_","~_").Replace("[","~[").Replace("]","~]")+"%";
        var rows=await database.QueryAsync<LookupEntry>("Catalog.Lookup","""
            DECLARE @Language char(2)=(SELECT Язык FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID());
            IF @Language IS NULL RETURN;
            """+";WITH Catalog AS ("+source+"),Ordered AS (SELECT Id,Caption,ROW_NUMBER() OVER(ORDER BY Caption,Id) AS RowNumber FROM Catalog WHERE Caption LIKE @Pattern ESCAPE N'~') SELECT Id,Caption FROM Ordered WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;",
            new{Pattern=pattern,page.Offset,EndRow=page.Offset+page.Size+1},token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(),rows.Count>page.Size);
    });
}
