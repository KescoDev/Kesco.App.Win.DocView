using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Условия принадлежности источнику SQL 2008 R2, общие для поисковых карточек, изображений, сообщений, лиц и связей.</summary>
/// <remarks>Never uses raw XML as SQL. The original saved XML is only an exact optimistic comparison parameter.
/// Root Found uses SID-restricted vwДокументыНайденные; saved queries use vwЗапросы's existing substitution rights.</remarks>
internal static class SearchResultsSql
{
    /// <summary>Строит контекст чтения для разрешённого псевдонима документа d; вызывающая сторона добавляет запрошенный идентификатор документа.</summary>
    internal static (string Prelude, string Predicate) For(SearchResultsContext context, Dictionary<string, object?> parameters)
    {
        if (context is SearchLinkedPreviewContext related)
        {
            var origin = For(related.Origin, parameters);
            parameters["PreviewSource"] = related.SourceDocumentId; parameters["PreviewTarget"] = related.TargetDocumentId;
            parameters["PreviewDirection"] = (int)related.Direction;
            // Внутренний d намеренно ограничивает исходное условие источником; переписывание псевдонимов и текста SQL не требуется.
            return (origin.Prelude, $"""
                d.КодДокумента=@PreviewTarget AND EXISTS(SELECT 1 FROM dbo.vwДокументы d
                  WHERE d.КодДокумента=@PreviewSource AND ({origin.Predicate}))
                AND EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов previewLink WHERE
                  (@PreviewDirection=0 AND previewLink.КодДокументаВытекающего=@PreviewSource AND previewLink.КодДокументаОснования=d.КодДокумента)
                  OR (@PreviewDirection=1 AND previewLink.КодДокументаОснования=@PreviewSource AND previewLink.КодДокументаВытекающего=d.КодДокумента))
                """);
        }
        parameters["SearchOwner"] = context.EmployeeId;
        parameters["SearchOrganization"] = context.OrganizationId;
        const string identity = """
            DECLARE @SearchOperator int,
            @SearchLanguage char (2);
            SELECT @SearchOperator = MIN (КодСотрудника),
            @SearchLanguage = MIN (Язык)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            HAVING COUNT (*) = 1;
            """;
        if (context is FoundDocumentContext)
            return (identity, """
                @SearchOperator IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.vwДокументыНайденные found
                  WHERE found.КодСотрудника=@SearchOwner AND found.КодДокумента=d.КодДокумента)
                """);
        var query = context switch { SavedQueryDocumentContext savedContext => savedContext.Query, AdHocQueryDocumentContext direct => direct.Query, _ => throw new ArgumentException("Unknown search context.") };
        var compiled = SqlFoundSearchStore.Compile(query);
        foreach (var item in compiled.Parameters) parameters[item.Key] = item.Value;
        // Только создаваемый SQL использует этот фиксированный элемент идентификатора; все пользовательские значения уже переданы отдельными параметрами.
        string predicate = compiled.Predicate.Replace("@Employee", "@SearchOperator", StringComparison.Ordinal);
        if (context is AdHocQueryDocumentContext)
            return (identity + compiled.Declarations, "@SearchOperator=@SearchOwner AND (" + predicate + ")");
        var saved = (SavedQueryDocumentContext)context;
        parameters["SearchQueryId"] = saved.Snapshot.Id; parameters["SearchQueryXml"] = saved.Snapshot.Xml;
        return (identity + compiled.Declarations, $"""
            @SearchOperator IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.vwЗапросы query
              WHERE query.КодЗапроса=@SearchQueryId AND query.КодСотрудника=@SearchOwner
                AND CONVERT(varbinary(max),CONVERT(nvarchar(max),query.[XML]))=CONVERT(varbinary(max),@SearchQueryXml))
            AND ({predicate})
            """);
    }

    /// <summary>Исходные метаданные GetFoundDocs/GetQueryDocs; владелец влияет на прочтение, организация — только на бухгалтерские отметки.</summary>
    internal const string Columns = """
        d.КодДокумента AS DocumentId,
        COALESCE(NULLIF(d.НазваниеДокумента,N''),CASE WHEN @SearchLanguage='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS Title,
        COALESCE(CASE WHEN @SearchLanguage='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS TypeName,
        COALESCE(d.НомерДокумента,N'') AS Number,d.ДатаДокумента AS DocumentDate,
        REPLACE(COALESCE(d.Описание,N''),CHAR(13)+CHAR(10),NCHAR(160)+N' ') AS Description,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.vwДокументыНеПрочитаны unread WHERE unread.КодДокумента=d.КодДокумента
          AND unread.КодСотрудника=@SearchOwner) THEN 0 ELSE 1 END) AS IsRead,
        d.КодИзображенияДокументаОсновного AS MainImageId,
        CASE WHEN EXISTS(SELECT 1 FROM dbo.БухПараметрыДокумента posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=0
            AND (@SearchOrganization IS NULL OR posted.КодБухгалтерии=@SearchOrganization))
          OR EXISTS(SELECT 1 FROM dbo.БухПараметрыДоговоров posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=0
            AND (@SearchOrganization IS NULL OR posted.КодБухгалтерии=@SearchOrganization)) THEN N'Б' ELSE N'' END
        + CASE WHEN EXISTS(SELECT 1 FROM dbo.БухПараметрыДокумента posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=1
            AND (@SearchOrganization IS NULL OR posted.КодБухгалтерии=@SearchOrganization))
          OR EXISTS(SELECT 1 FROM dbo.БухПараметрыДоговоров posted WHERE posted.КодДокумента=d.КодДокумента AND posted.ТипБазы=1
            AND (@SearchOrganization IS NULL OR posted.КодБухгалтерии=@SearchOrganization)) THEN N'Р' ELSE N'' END AS AccountingMarks
        """;
}
