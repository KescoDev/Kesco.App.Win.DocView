namespace DocView.Persistence.SqlServer;

internal static partial class FolderRuleSql
{
    /// <summary>Ручной просмотр только для чтения по исходным правилам; полномочия изменения остаются у исходной процедуры.</summary>
    /// <remarks>Source: unchanged sp_ПрименитьПравилоПапкиДокументов snapshot, body before membership INSERT/DELETE.
    /// Preserves authorized-view scope and original negative-link defect (DIV-057/059 correction superseded).
    /// The sample/counts are advisory, not a CAS or causally attributed undo receipt. No physical table writes.</remarks>
    internal static string OriginalPreview => WorkAuthorizationSql.Read + FolderRead + Originals + RevisionGuard + ReferenceGuard + """
        IF @SourceId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @SourceId
            AND КодСотрудника = @EmployeeId)
        BEGIN
            SELECT 2 AS Outcome;
            RETURN;
        END;
        IF @SourceId = @FolderId
        AND @IncludeSubfolders = 0
        BEGIN
            SELECT 0 AS Outcome,
            0 AS Matched,
            0 AS Added,
            0 AS Removed;
            RETURN;
        END;
        DECLARE @КодПравилаПапкиДокументов int = @RuleId,
        @КодПапкиПрименения int = @SourceId,
        @ПрименятьВоВложенных bit = @IncludeSubfolders;
        """ + OriginalMatching + """
            DECLARE @Matched int = (
                SELECT COUNT (DISTINCT КодДокумента)
                FROM @УдовлетворяющиеДокументы);
            IF @Matched > 1000
            BEGIN
                SELECT 8 AS Outcome;
                RETURN;
            END;
            DECLARE @Added int = (
                SELECT COUNT (DISTINCT x.КодДокумента)
                FROM @УдовлетворяющиеДокументы x
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументыВРаботе w
                    WHERE w.КодДокумента = x.КодДокумента
                    AND w.КодПапкиДокументов = @FolderId));
            DECLARE @Removed int = (
                SELECT COUNT (DISTINCT x.КодДокумента)
                FROM @УдовлетворяющиеДокументы x
                WHERE @SourceId IS NULL
                AND EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументыВРаботе w
                    WHERE w.КодДокумента = x.КодДокумента
                    AND w.КодПапкиДокументов IS NULL));
            SELECT 0 AS Outcome,
            @Matched AS Matched,
            @Added AS Added,
            @Removed AS Removed,
            m.КодДокумента AS DocumentId
            FROM (
                SELECT 1 AS Anchor) a
            LEFT
            JOIN (
                SELECT DISTINCT TOP (100) КодДокумента
                FROM @УдовлетворяющиеДокументы
                ORDER BY КодДокумента) m ON 1 = 1
            ORDER BY m.КодДокумента;
            """;

    /// <summary>Исходный контракт сопоставления только для чтения без серверных операторов изменения и клиентских поправок.</summary>
    private const string OriginalMatching = """
        DECLARE @КодПапкиДокументов int
        DECLARE @Режим tinyint,
        @КодСотрудникаОтправителя int,
        @КодСотрудникаПолучателя int,
        @КодСотрудникаПодписавшего int,
        @КодТипаДокумента int,
        @РежимПоискаТипов tinyint,
        @КодЛица int,
        @КодДокумента int,
        @Сообщение varchar (300)
        DECLARE @КодСотрудникаНеПодписавшего int,
        @КодОтсутствующегоЛица int,
        @КодДокументаНеСвязаного int
        DECLARE @Parent int,
        @L int,
        @R int
        DECLARE @ТипыДокументаУточняющиеСинонимы TABLE (КодТипаДокумента int)
        DECLARE @ДокументыОснования TABLE (КодДокумента int, UNIQUE (КодДокумента) WITH (IGNORE_DUP_KEY = ON))
        DECLARE @ДокументыВытекающие TABLE (КодДокумента int, UNIQUE (КодДокумента) WITH (IGNORE_DUP_KEY = ON))
        DECLARE @ДокументыОснованияНесвязанные TABLE (КодДокумента int, UNIQUE (КодДокумента) WITH (IGNORE_DUP_KEY = ON))
        DECLARE @ДокументыВытекающиеНесвязанные TABLE (КодДокумента int, UNIQUE (КодДокумента) WITH (IGNORE_DUP_KEY = ON))
        DECLARE @ПапкиПрименения TABLE (КодПапкиДокументов int)
        DECLARE @УдовлетворяющиеДокументы TABLE (КодДокумента int) SET NOCOUNT ON
        SELECT @КодПапкиДокументов = КодПапкиДокументов,
        @Режим = Режим,
        @КодСотрудникаОтправителя = КодСотрудникаОтправителя,
        @КодСотрудникаПолучателя = КодСотрудникаПолучателя,
        @КодСотрудникаПодписавшего = КодСотрудникаПодписавшего,
        @КодТипаДокумента = КодТипаДокумента,
        @РежимПоискаТипов = РежимПоискаТипов,
        @КодЛица = КодЛица,
        @КодДокумента = КодДокумента,
        @Сообщение = Сообщение,
        @КодСотрудникаНеПодписавшего = КодСотрудникаНеПодписавшего,
        @КодОтсутствующегоЛица = КодОтсутствующегоЛица,
        @КодДокументаНеСвязаного = КодДокументаНеСвязаного
        FROM dbo.vwПравилаПапкиДокументов
        WHERE КодПравилаПапкиДокументов = @КодПравилаПапкиДокументов
        IF @КодПапкиПрименения IS NULL
        BEGIN
            IF @ПрименятьВоВложенных = 1
            INSERT @ПапкиПрименения (КодПапкиДокументов)
            SELECT КодПапкиДокументов
            FROM vwПапкиДокументов
            WHERE КодПапкиДокументов <> @КодПапкиДокументов
        END
        ELSE
        BEGIN
            IF @ПрименятьВоВложенных = 1
            INSERT @ПапкиПрименения (КодПапкиДокументов)
            SELECT vwПапкиДокументов.КодПапкиДокументов
            FROM vwПапкиДокументов
            INNER
            JOIN vwПапкиДокументов Root ON vwПапкиДокументов.L >= Root.L
            AND vwПапкиДокументов.R <= Root.R
            WHERE Root.КодПапкиДокументов = @КодПапкиПрименения
            AND vwПапкиДокументов.КодПапкиДокументов <> @КодПапкиДокументов
            ELSE
            IF @КодПапкиПрименения = @КодПапкиДокументов
            RETURN
            ELSE
            INSERT @ПапкиПрименения (КодПапкиДокументов)
            SELECT КодПапкиДокументов
            FROM vwПапкиДокументов
            WHERE КодПапкиДокументов = @КодПапкиПрименения
        END
        IF @КодТипаДокумента IS NOT NULL
        BEGIN
            SELECT @Parent = Parent,
            @L = L,
            @R = R
            FROM ТипыДокументов
            WHERE КодТипаДокумента = @КодТипаДокумента
            INSERT @ТипыДокументаУточняющиеСинонимы (КодТипаДокумента) VALUES (@КодТипаДокумента)
            IF @РежимПоискаТипов & 1 > 0
            INSERT @ТипыДокументаУточняющиеСинонимы (КодТипаДокумента)
            SELECT КодТипаДокумента
            FROM ТипыДокументов
            WHERE L > @L
            AND R < @R
            IF @РежимПоискаТипов & 2 > 0
            AND @Parent IS NOT NULL
            AND EXISTS (
                SELECT *
                FROM ТипыДокументов
                WHERE КодТипаДокумента = @Parent
                AND ТипДокумента IS NULL)
            INSERT @ТипыДокументаУточняющиеСинонимы (КодТипаДокумента)
            SELECT КодТипаДокумента
            FROM ТипыДокументов
            WHERE Parent = @Parent
            AND КодТипаДокумента <> @КодТипаДокумента
        END
        IF @КодДокумента IS NOT NULL
        BEGIN
            INSERT @ДокументыОснования (КодДокумента)
            SELECT DISTINCT КодДокументаОснования
            FROM vwСвязиДокументов
            WHERE КодДокументаВытекающего = @КодДокумента WHILE @@ROWCOUNT > 0
            BEGIN
                INSERT @ДокументыОснования (КодДокумента)
                SELECT DISTINCT КодДокументаОснования
                FROM vwСвязиДокументов
                WHERE КодДокументаВытекающего IN (
                    SELECT КодДокумента
                    FROM @ДокументыОснования)
            END
            INSERT @ДокументыВытекающие (КодДокумента)
            SELECT DISTINCT КодДокументаВытекающего
            FROM vwСвязиДокументов
            WHERE КодДокументаОснования = @КодДокумента WHILE @@ROWCOUNT > 0
            BEGIN
                INSERT @ДокументыВытекающие (КодДокумента)
                SELECT DISTINCT КодДокументаВытекающего
                FROM vwСвязиДокументов
                WHERE КодДокументаОснования IN (
                    SELECT КодДокумента
                    FROM @ДокументыВытекающие)
            END
        END
        IF @КодДокументаНеСвязаного IS NOT NULL
        BEGIN
            INSERT @ДокументыОснованияНесвязанные (КодДокумента)
            SELECT DISTINCT КодДокументаОснования
            FROM vwСвязиДокументов
            WHERE КодДокументаВытекающего = @КодДокументаНеСвязаного WHILE @@ROWCOUNT > 0
            BEGIN
                INSERT @ДокументыОснованияНесвязанные (КодДокумента)
                SELECT DISTINCT КодДокументаОснования
                FROM vwСвязиДокументов
                WHERE КодДокументаВытекающего IN (
                    SELECT КодДокумента
                    FROM @ДокументыОснованияНесвязанные)
            END
            INSERT @ДокументыВытекающиеНесвязанные (КодДокумента)
            SELECT DISTINCT КодДокументаВытекающего
            FROM vwСвязиДокументов
            WHERE КодДокументаОснования = @КодДокументаНеСвязаного WHILE @@ROWCOUNT > 0
            BEGIN
                INSERT @ДокументыВытекающиеНесвязанные (КодДокумента)
                SELECT DISTINCT КодДокументаВытекающего
                FROM vwСвязиДокументов
                WHERE КодДокументаОснования IN (
                    SELECT КодДокумента
                    FROM @ДокументыВытекающиеНесвязанные)
            END
        END
        INSERT @УдовлетворяющиеДокументы (КодДокумента)
        SELECT DISTINCT КодДокумента
        FROM vwДокументыВРаботе
        WHERE ((@Режим = 1
                AND EXISTS (
                    SELECT *
                    FROM Сообщения
                    WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                    AND КодСотрудникаОтправителя = vwДокументыВРаботе.КодСотрудника))
            OR (@Режим = 2
                AND EXISTS (
                    SELECT *
                    FROM Сообщения
                    INNER
                    JOIN ПолучателиСообщений ON Сообщения.КодСообщения = ПолучателиСообщений.КодСообщения
                    WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                    AND КодСотрудникаПолучателя = vwДокументыВРаботе.КодСотрудника)))
        AND (@КодСотрудникаОтправителя IS NULL
            OR EXISTS (
                SELECT *
                FROM Сообщения
                INNER
                JOIN ПолучателиСообщений ON Сообщения.КодСообщения = ПолучателиСообщений.КодСообщения
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND КодСотрудникаПолучателя = vwДокументыВРаботе.КодСотрудника
                AND КодСотрудникаОтправителя = @КодСотрудникаОтправителя))
        AND (@КодСотрудникаПолучателя IS NULL
            OR EXISTS (
                SELECT *
                FROM Сообщения
                INNER
                JOIN ПолучателиСообщений ON Сообщения.КодСообщения = ПолучателиСообщений.КодСообщения
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND КодСотрудникаПолучателя = @КодСотрудникаПолучателя
                AND КодСотрудникаОтправителя = vwДокументыВРаботе.КодСотрудника))
        AND (@КодСотрудникаПодписавшего IS NULL
            OR EXISTS (
                SELECT *
                FROM ПодписиДокументов
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND ISNULL (КодСотрудникаЗА, КодСотрудника) = @КодСотрудникаПодписавшего
                AND ТипПодписи <> 101))
        AND (@КодТипаДокумента IS NULL
            OR EXISTS (
                SELECT *
                FROM Документы
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND КодТипаДокумента IN (
                    SELECT КодТипаДокумента
                    FROM @ТипыДокументаУточняющиеСинонимы)))
        AND (@КодЛица IS NULL
            OR EXISTS (
                SELECT *
                FROM ЛицаДокументов
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND КодЛица = @КодЛица))
        AND (@КодДокумента IS NULL
            OR КодДокумента = @КодДокумента
            OR КодДокумента IN (
                SELECT *
                FROM @ДокументыОснования
                UNION
                SELECT *
                FROM @ДокументыВытекающие))
        AND (@Сообщение IS NULL
            OR EXISTS (
                SELECT *
                FROM Сообщения
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND Сообщение LIKE '%' + Инвентаризация.dbo.fn_ReplaceKeySymbols (@Сообщение) + '%'))
        AND (@КодДокументаНеСвязаного IS NULL
            OR @КодДокументаНеСвязаного <> @КодДокумента
            AND @КодДокументаНеСвязаного IN (
                SELECT *
                FROM @ДокументыОснованияНесвязанные
                UNION
                SELECT *
                FROM @ДокументыОснованияНесвязанные))
        AND (@КодСотрудникаНеПодписавшего IS NULL
            OR NOT EXISTS (
                SELECT *
                FROM ПодписиДокументов
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND ISNULL (КодСотрудникаЗА, КодСотрудника) = @КодСотрудникаНеПодписавшего
                AND ТипПодписи <> 101))
        AND (@КодОтсутствующегоЛица IS NULL
            OR NOT EXISTS (
                SELECT *
                FROM ЛицаДокументов
                WHERE КодДокумента = vwДокументыВРаботе.КодДокумента
                AND КодЛица = @КодОтсутствующегоЛица))
        AND (КодПапкиДокументов IN (
                SELECT *
                FROM @ПапкиПрименения)
            OR (КодПапкиДокументов IS NULL
                AND @КодПапкиПрименения IS NULL))
        """;
}
