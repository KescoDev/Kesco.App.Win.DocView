using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 catalog query composition; fixed identifiers only, all context values parameterized.</summary>
/// <remarks>Replaces unpaged legacy procedures under DIV-031/032. No NOLOCK authorization reads,
/// no connections/DDL. Filter2Date remains database-owned; PostgreSQL needs a separate implementation.</remarks>
internal static class CatalogSql
{
    /// <summary>Maps a captured immutable context to provider parameters, never an executing employee supplied by UI.</summary>
    internal static Dictionary<string,object?> Parameters(CatalogPath path,CatalogPreferences prefs,PageRequest? page=null) => new()
    {
        ["Organization"]=prefs.CurrentOrganizationId,["Grouping"]=prefs.Order,["Sublevels"]=prefs.IncludeSublevels,
        ["DocumentFilter"]=prefs.DocumentDateFilter,["ArchiveFilter"]=prefs.ArchiveDateFilter,
        ["Person"]=path.PersonId,["Type"]=path.TypeId,["Offset"]=page?.Offset??0,["EndRow"]=(page?.Offset??0)+(page?.Size??100)+1
    };
    /// <summary>Current context must still equal the captured snapshot before a read or grant can use it.</summary>
    internal const string MatchesPreferences="""
        EXISTS(SELECT 1 FROM dbo.Настройки settings WHERE settings.SID=SUSER_SID()
          AND ISNULL(settings.КодЛица,0)=ISNULL(@Organization,0) AND settings.ПорядокГруппировки=@Grouping
          AND settings.ДокументыПодуровней=@Sublevels AND settings.ФильтрДатыДокумента=@DocumentFilter
          AND settings.ФильтрДатыАрхивирования=@ArchiveFilter)
        """;
    /// <summary>Read-only validation has no settings initialization or implicit preference reset.</summary>
    internal static string ReadGuard => $"IF NOT ({MatchesPreferences}) BEGIN RAISERROR('Catalog context changed; refresh required',16,1); RETURN; END;";
    /// <summary>Consistent calendar cutoffs evaluated once per command with server UTC.</summary>
    internal const string Dates="DECLARE @DocumentFrom smalldatetime=dbo.Filter2Date(@DocumentFilter,GETUTCDATE()), @ArchiveFrom smalldatetime=dbo.Filter2Date(@ArchiveFilter,GETUTCDATE());";
    /// <summary>Shared rights/organization/dates predicate, independent of grouped person/type constraints.</summary>
    internal const string BaseFilter="""
        (@Organization IS NULL OR EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов organization WHERE organization.КодДокумента=d.КодДокумента AND organization.КодЛица=@Organization))
        AND (@DocumentFilter=0 OR d.ДатаДокумента>=@DocumentFrom)
        AND (@ArchiveFilter=0 OR EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента AND image.Сохранено>=@ArchiveFrom))
        """;
    /// <summary>Preserves L:0 no-person/internal meaning relative to the current organization.</summary>
    internal const string PersonFilter="""
        (@Person IS NULL OR (@Person>0 AND EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов person WHERE person.КодДокумента=d.КодДокумента AND person.КодЛица=@Person))
         OR (@Person=0 AND NOT EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов otherPerson WHERE otherPerson.КодДокумента=d.КодДокумента AND (@Organization IS NULL OR otherPerson.КодЛица<>@Organization))))
        """;
    /// <summary>Current type filter, exact for leaf mode and nested-set for documents-under-sublevels mode.</summary>
    internal const string TypeFilter="""
        (@Type IS NULL OR (@Sublevels=0 AND d.КодТипаДокумента=@Type) OR (@Sublevels=1 AND EXISTS(
          SELECT 1 FROM dbo.ТипыДокументов child JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R
          WHERE parent.КодТипаДокумента=@Type AND child.КодТипаДокумента=d.КодТипаДокумента)))
        """;
    /// <summary>Whole document selection reused by lists, cards and type-8 folder grants.</summary>
    internal static string DocumentFilter => $"{BaseFilter} AND {PersonFilter} AND {TypeFilter}";
    /// <summary>Catalog title/read/accounting presentation facts from the original list contract.</summary>
    internal const string DocumentColumns="""
        d.КодДокумента AS DocumentId,d.КодТипаДокумента AS TypeId,
        COALESCE(CASE WHEN @Language='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS TypeName,
        COALESCE(NULLIF(d.НазваниеДокумента,N''),CASE WHEN @Language='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS Title,
        COALESCE(d.НомерДокумента,N'') AS Number,d.ДатаДокумента AS DocumentDate,
        REPLACE(COALESCE(d.Описание,N''),CHAR(13)+CHAR(10),NCHAR(160)+N' ') AS Description,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.vwДокументыНеПрочитаны unread WHERE unread.КодДокумента=d.КодДокумента AND unread.КодСотрудника=@Employee) THEN 0 ELSE 1 END) AS IsRead,
        d.КодИзображенияДокументаОсновного AS MainImageId,
        CASE WHEN (@Organization IS NULL OR EXISTS(SELECT 1 FROM Инвентаризация.dbo.ЛицаЗаказчики company WHERE company.КодЛица=@Organization AND company.Buh1s>0))
          AND ((@AccountingType>0 AND EXISTS(SELECT 1 FROM dbo.БухПараметрыДокумента posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=0 AND (@Organization IS NULL OR posted.КодБухгалтерии=@Organization)))
            OR (@AccountingDirectory>0 AND EXISTS(SELECT 1 FROM dbo.БухПараметрыДоговоров posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=0 AND (@Organization IS NULL OR posted.КодБухгалтерии=@Organization)))) THEN N'Б' ELSE N'' END
        + CASE WHEN (@Organization IS NULL OR EXISTS(SELECT 1 FROM Инвентаризация.dbo.ЛицаЗаказчики company WHERE company.КодЛица=@Organization AND company.Buh1sF>0))
          AND ((@AccountingType>0 AND EXISTS(SELECT 1 FROM dbo.БухПараметрыДокумента posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=1 AND (@Organization IS NULL OR posted.КодБухгалтерии=@Organization)))
            OR (@AccountingDirectory>0 AND EXISTS(SELECT 1 FROM dbo.БухПараметрыДоговоров posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=1 AND (@Organization IS NULL OR posted.КодБухгалтерии=@Organization)))) THEN N'Р' ELSE N'' END AS AccountingMarks
        """;
    /// <summary>Principal and selected-type accounting scope, evaluated once before paged metadata projection.</summary>
    internal const string DocumentPrelude="""
        DECLARE @Employee int,@Language char(2),@AccountingType int=1,@AccountingDirectory int=1;
        SELECT @Employee=КодСотрудника,@Language=Язык FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @Type IS NOT NULL
          SELECT @AccountingType=MAX(CONVERT(int,child.Бухгалтерский)),@AccountingDirectory=MAX(CONVERT(int,child.БухгалтерскийСправочник))
          FROM dbo.ТипыДокументов child JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R
          WHERE parent.КодТипаДокумента=@Type AND (@Sublevels=1 OR child.КодТипаДокумента=@Type);
        """;
    /// <summary>Returns stable children while type hierarchy changes replace the current T component.</summary>
    internal static string Children(CatalogPath path,CatalogPreferences prefs,Dictionary<string,object?> parameters,bool locate=false)
    {
        var sources=new List<string>(); int consumed=path.Order.Length;
        void Types(int level,int? parent,bool filterExactType)
        {
            string suffix="Child"+level;
            parameters[suffix+"Parent"]=parent;
            string prefix=path.TypeId is null ? path.Value+"\\T:" : path.Value[..path.Value.IndexOf("\\T:",StringComparison.Ordinal)]+"\\T:";
            parameters[suffix+"Prefix"]=prefix;
            bool hasFollowing=(path.TypeId is null?consumed+1:consumed)<prefs.Order.Length;
            parameters[suffix+"Following"]=hasFollowing;
            string exact=filterExactType?"AND (@Type IS NULL OR d.КодТипаДокумента=@Type)":"";
            sources.Add($"""
                SELECT @{suffix}Prefix+CONVERT(varchar(11),root.КодТипаДокумента) AS Path,
                  COALESCE(CASE WHEN @Language='en' THEN root.TypeDoc ELSE root.ТипДокумента END,dbo.fn_СинонимыТиповДокументов(root.КодТипаДокумента,@Language)) AS Caption,
                  CASE WHEN root.ТипДокумента IS NULL THEN 1 ELSE 0 END AS Kind,
                  CONVERT(bit,CASE WHEN root.R-root.L>1 OR @{suffix}Following=1 THEN 1 ELSE 0 END) AS HasChildren,
                  {level} AS Level,root.L AS SortOrder
                FROM dbo.ТипыДокументов root WHERE (root.Parent=@{suffix}Parent OR root.Parent IS NULL AND @{suffix}Parent IS NULL)
                  AND EXISTS(SELECT 1 FROM dbo.vwДокументы d JOIN dbo.ТипыДокументов real ON real.КодТипаДокумента=d.КодТипаДокумента
                    WHERE real.L>=root.L AND real.R<=root.R AND {BaseFilter} AND {PersonFilter} {exact})
                """);
        }
        if(path.Segments.LastOrDefault()?.Axis==CatalogAxis.Type)Types(0,path.TypeId,false);
        if(consumed<prefs.Order.Length)
        {
            char axis=prefs.Order[consumed];
            if(axis=='T')Types(1,null,false);
            else
            {
                parameters["PersonPrefix"]=path.Value+"\\L:";parameters["PersonFollowing"]=consumed+1<prefs.Order.Length;
                sources.Add($"""
                    SELECT @PersonPrefix+CONVERT(varchar(11),people.Id) AS Path,
                      CASE WHEN people.Id=0 THEN CASE WHEN @Organization IS NULL THEN CASE WHEN @Language='en' THEN N'<person not selected>' ELSE N'<лицо не указано>' END
                        ELSE COALESCE((SELECT Кличка FROM Справочники.dbo.vwЛица WHERE КодЛица=@Organization),N'')+CASE WHEN @Language='en' THEN N' <internal documents>' ELSE N' <внутренние документы>' END END ELSE person.Кличка END AS Caption,
                      CASE WHEN people.Id=0 THEN CASE WHEN @Organization IS NULL THEN 4 ELSE 5 END WHEN person.ТипЛица=2 THEN 3 ELSE 2 END AS Kind,
                      CONVERT(bit,@PersonFollowing) AS HasChildren,1 AS Level,0 AS SortOrder
                    FROM (SELECT DISTINCT ISNULL(link.КодЛица,0) AS Id FROM dbo.vwДокументы d
                      LEFT JOIN dbo.vwЛицаДокументов link ON link.КодДокумента=d.КодДокумента AND (@Organization IS NULL OR link.КодЛица<>@Organization)
                      WHERE {BaseFilter} AND (@Type IS NULL OR d.КодТипаДокумента=@Type)) people
                    LEFT JOIN Справочники.dbo.vwЛица person ON person.КодЛица=people.Id
                    WHERE people.Id=0 OR person.КодЛица IS NOT NULL
                    """);
            }
        }
        if(sources.Count==0)return ReadGuard+(locate?"SELECT CAST(NULL AS bigint) AS Position WHERE 1=0;":"SELECT CAST(NULL AS varchar(50)) AS Path,CAST(NULL AS nvarchar(1000)) AS Caption,0 AS Kind,CAST(0 AS bit) AS HasChildren WHERE 1=0;");
        return ReadGuard+Dates+"DECLARE @Language char(2)=(SELECT Язык FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID());"+
            ";WITH Nodes AS ("+string.Join(" UNION ",sources)+"), Ordered AS (SELECT *,ROW_NUMBER() OVER(ORDER BY Level,SortOrder,Caption,Path) AS RowNumber FROM Nodes) "+
            (locate?"SELECT RowNumber-1 AS Position FROM Ordered WHERE Path=@TargetPath;":"SELECT Path,Caption,Kind,HasChildren FROM Ordered WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;");
    }
}
