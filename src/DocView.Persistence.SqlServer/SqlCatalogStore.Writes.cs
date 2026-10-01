using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Catalog mutations use the existing executor's single transaction and retain original triggers.</summary>
public sealed partial class SqlCatalogStore
{
    /// <summary>Locks the principal and its settings key/range to serialize initialization, CAS and shares.</summary>
    private const string WritePrelude="""
        IF (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WITH(HOLDLOCK) WHERE SID=SUSER_SID())<>1
          BEGIN SELECT 2 AS Outcome,0 AS ChangedCount; RETURN; END;
        DECLARE @SettingsCount int=(SELECT COUNT(*) FROM dbo.Настройки WITH(UPDLOCK,HOLDLOCK) WHERE SID=SUSER_SID());
        """;
    /// <inheritdoc />
    public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value,CatalogPreferences? expected,CancellationToken token)=>Translate(async()=>
    {
        var parameters=CatalogSql.Parameters(CatalogPath.Root,value);parameters["Expected"]=expected is not null;
        parameters["ExpectedOrganization"]=expected?.CurrentOrganizationId;parameters["ExpectedGrouping"]=expected?.Order;
        parameters["ExpectedSublevels"]=expected?.IncludeSublevels;parameters["ExpectedDocumentFilter"]=expected?.DocumentDateFilter;parameters["ExpectedArchiveFilter"]=expected?.ArchiveDateFilter;
        var rows=await database.WriteAsync<CatalogWriteReceipt>("Catalog.Preferences",WritePrelude+"""
            IF (@Expected=0 AND @SettingsCount<>0) OR (@Expected=1 AND NOT EXISTS(SELECT 1 FROM dbo.Настройки WHERE SID=SUSER_SID()
              AND ISNULL(КодЛица,0)=ISNULL(@ExpectedOrganization,0) AND ПорядокГруппировки=@ExpectedGrouping
              AND ДокументыПодуровней=@ExpectedSublevels AND ФильтрДатыДокумента=@ExpectedDocumentFilter AND ФильтрДатыАрхивирования=@ExpectedArchiveFilter))
              BEGIN SELECT 1 AS Outcome,0 AS ChangedCount; RETURN; END;
            IF NOT EXISTS(SELECT 1 FROM Справочники.dbo.vwЛицаХолдингаСотрудника WHERE ISNULL(КодЛица,0)=ISNULL(@Organization,0))
              BEGIN SELECT 3 AS Outcome,0 AS ChangedCount; RETURN; END;
            IF @Expected=0
              INSERT dbo.Настройки(SID,КодЛица,ПорядокГруппировки,ДокументыПодуровней,ФильтрДатыДокумента,ФильтрДатыАрхивирования)
                VALUES(SUSER_SID(),@Organization,@Grouping,@Sublevels,@DocumentFilter,@ArchiveFilter);
            ELSE
              UPDATE dbo.Настройки SET КодЛица=@Organization,ПорядокГруппировки=@Grouping,ДокументыПодуровней=@Sublevels,
                ФильтрДатыДокумента=@DocumentFilter,ФильтрДатыАрхивирования=@ArchiveFilter WHERE SID=SUSER_SID();
            SELECT 0 AS Outcome,1 AS ChangedCount;
            """,parameters,token).ConfigureAwait(false);return rows.Single();
    });
    /// <inheritdoc />
    public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request,CancellationToken token)=>Translate(async()=>
    {
        var parameters=CatalogSql.Parameters(request.Path,request.Preferences);parameters["Recipient"]=request.RecipientId;
        string sql=WritePrelude+$"""
            IF NOT ({CatalogSql.MatchesPreferences}) BEGIN SELECT 1 AS Outcome,0 AS ChangedCount; RETURN; END;
            IF NOT EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WITH(HOLDLOCK) WHERE КодСотрудника=@Recipient)
              BEGIN SELECT 4 AS Outcome,0 AS ChangedCount; RETURN; END;
            IF NOT EXISTS(SELECT 1 FROM dbo.ТипыДокументов WHERE КодТипаДокумента=@Type)
              OR (@Person>0 AND NOT EXISTS(SELECT 1 FROM Справочники.dbo.vwЛица WHERE КодЛица=@Person))
              BEGIN SELECT 5 AS Outcome,0 AS ChangedCount; RETURN; END;
            {CatalogSql.Dates}
            INSERT dbo.ПраваДокументы(КодДокумента,КодСотрудника,ТипПрав)
              SELECT d.КодДокумента,@Recipient,8 FROM dbo.vwДокументы d
              WHERE @ShowsDocuments=1 AND {CatalogSql.DocumentFilter} AND d.Защищен=0
                AND NOT EXISTS(SELECT 1 FROM dbo.ПраваДокументы rights WITH(UPDLOCK,HOLDLOCK) WHERE rights.КодДокумента=d.КодДокумента AND rights.КодСотрудника=@Recipient);
            SELECT 0 AS Outcome,@@ROWCOUNT AS ChangedCount;
            """;
        parameters["ShowsDocuments"]=request.Preferences.ShowsDocuments(request.Path);
        var rows=await database.WriteAsync<CatalogWriteReceipt>("Catalog.Share",sql,parameters,token).ConfigureAwait(false);return rows.Single();
    });
}
