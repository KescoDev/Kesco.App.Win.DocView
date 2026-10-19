using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Построение запросов каталога SQL 2008 R2 только с постоянными идентификаторами; все значения контекста параметризованы.</summary>
/// <remarks>Original tree/display calls are separate; these predicates guard captured cards and related workflows.
/// No connections/DDL. Filter2Date remains database-owned; PostgreSQL needs a separate implementation.</remarks>
internal static class CatalogSql
{
    /// <summary>Сопоставляет зафиксированный неизменный контекст параметрам поставщика, а не исполнителю, переданному интерфейсом.</summary>
    internal static Dictionary<string, object?> Parameters(CatalogPath path, CatalogPreferences prefs, PageRequest? page = null) => new()
    {
        ["Organization"] = prefs.CurrentOrganizationId,
        ["Grouping"] = prefs.Order,
        ["Sublevels"] = prefs.IncludeSublevels,
        ["DocumentFilter"] = prefs.DocumentDateFilter,
        ["ArchiveFilter"] = prefs.ArchiveDateFilter,
        ["Person"] = path.PersonId,
        ["Type"] = path.TypeId,
        ["Offset"] = page?.Offset ?? 0,
        ["EndRow"] = (page?.Offset ?? 0) + (page?.Size ?? 100) + 1
    };
    /// <summary>Текущий контекст должен совпадать с зафиксированным снимком до использования чтением и выдачей разрешения.</summary>
    internal const string MatchesPreferences = """
        EXISTS(SELECT 1 FROM dbo.Настройки settings WHERE settings.SID=SUSER_SID()
          AND ISNULL(settings.КодЛица,0)=ISNULL(@Organization,0) AND settings.ПорядокГруппировки=@Grouping
          AND settings.ДокументыПодуровней=@Sublevels AND settings.ФильтрДатыДокумента=@DocumentFilter
          AND settings.ФильтрДатыАрхивирования=@ArchiveFilter)
        """;
    /// <summary>Проверка чтением не инициализирует настройки и не сбрасывает предпочтения неявно.</summary>
    internal static string ReadGuard => $"IF NOT ({MatchesPreferences}) BEGIN RAISERROR('Catalog context changed; refresh required',16,1); RETURN; END;";
    /// <summary>Согласованные календарные границы, однократно определяемые каждой командой по серверному UTC.</summary>
    internal const string Dates = """
        DECLARE @DocumentFrom smalldatetime = dbo.Filter2Date (@DocumentFilter, GETUTCDATE ()),
        @ArchiveFrom smalldatetime = dbo.Filter2Date (@ArchiveFilter, GETUTCDATE ());
        """;
    /// <summary>Общее условие прав, организации и дат, независимое от ограничений группировки лица и типа.</summary>
    internal const string BaseFilter = """
        (@Organization IS NULL OR EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов organization WHERE organization.КодДокумента=d.КодДокумента AND organization.КодЛица=@Organization))
        AND (@DocumentFilter=0 OR d.ДатаДокумента>=@DocumentFrom)
        AND (@ArchiveFilter=0 OR EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента AND image.Сохранено>=@ArchiveFrom))
        """;
    /// <summary>Сохраняет смысл L:0 как отсутствия лица или внутреннего документа относительно текущей организации.</summary>
    internal const string PersonFilter = """
        (@Person IS NULL OR (@Person>0 AND EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов person WHERE person.КодДокумента=d.КодДокумента AND person.КодЛица=@Person))
         OR (@Person=0 AND NOT EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов otherPerson WHERE otherPerson.КодДокумента=d.КодДокумента AND (@Organization IS NULL OR otherPerson.КодЛица<>@Organization))))
        """;
    /// <summary>Текущий фильтр типа: точный для листьев и по вложенному множеству для документов подуровней.</summary>
    internal const string TypeFilter = """
        (@Type IS NULL OR (@Sublevels=0 AND d.КодТипаДокумента=@Type) OR (@Sublevels=1 AND EXISTS(
          SELECT 1 FROM dbo.ТипыДокументов child JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R
          WHERE parent.КодТипаДокумента=@Type AND child.КодТипаДокумента=d.КодТипаДокумента)))
        """;
    /// <summary>Полный выбор документов, общий для списков, карточек и разрешений папок типа 8.</summary>
    internal static string DocumentFilter => $"{BaseFilter} AND {PersonFilter} AND {TypeFilter}";
    /// <summary>Сведения отображения названия, прочтения и бухгалтерии каталога из исходного контракта списка.</summary>
    internal const string DocumentColumns = """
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
    /// <summary>Пользователь и бухгалтерская область выбранного типа, определяемые однократно до постраничного получения метаданных.</summary>
    internal const string DocumentPrelude = """
        DECLARE @Employee int,
        @Language char (2),
        @AccountingType int = 1,
        @AccountingDirectory int = 1;
        SELECT @Employee = КодСотрудника,
        @Language = Язык
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        IF @Type IS NOT NULL
        SELECT @AccountingType = MAX (CONVERT (int, child.Бухгалтерский)),
        @AccountingDirectory = MAX (CONVERT (int, child.БухгалтерскийСправочник))
        FROM dbo.ТипыДокументов child
        JOIN dbo.ТипыДокументов parent ON child.L >= parent.L
        AND child.R <= parent.R
        WHERE parent.КодТипаДокумента = @Type
        AND (@Sublevels = 1
            OR child.КодТипаДокумента = @Type);
        """;
}
