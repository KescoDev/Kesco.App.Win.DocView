using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Совместимая с SQL 2008 R2 проверка общей области; прямое рабочее чтение требует этой защиты и независимых представлений документов.</summary>
internal static class SharedFolderSql
{
    /// <summary>Проверяет единственного исполнителя и блокирует сопоставления общего доступа и замещения для записи без подмены владельца папки.</summary>
    internal static string Actor(bool write) => write ? """
        DECLARE @Actor int,
        @Common int,
        @AuthorizationLock int;
        SELECT @Actor = КодСотрудника,
        @Common = КодОбщегоСотрудника
        FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        SELECT @AuthorizationLock = КодЗамещенияСотрудников
        FROM Инвентаризация.dbo.ЗамещенияСотрудников WITH (HOLDLOCK)
        WHERE КодСотрудникаЗамещающего = @Actor
        OR КодСотрудникаЗамещающего = @Common;
        
        """ : """
            IF (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            RETURN;
            
            """;

    /// <summary>Только физическая принадлежность текущей общей папке удовлетворяет чтению документа из общего источника.</summary>
    internal const string MembershipFilter = """
        EXISTS(SELECT 1 FROM dbo.ДокументыВРаботе sw
          WHERE sw.КодДокумента=d.КодДокумента AND sw.КодСотрудника=@SharedOwner AND sw.КодПапкиДокументов=@SharedFolder)
        AND EXISTS(SELECT 1 FROM dbo.vwПапкиДокументовОбщийДоступ sf
          WHERE sf.КодСотрудника=@SharedOwner AND sf.КодПапкиДокументов=@SharedFolder AND sf.Права IN(0,1))
        """;

    internal static string FolderGuard => Actor(false) + """
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументовОбщийДоступ
            WHERE КодСотрудника = @SharedOwner
            AND КодПапкиДокументов = @SharedFolder
            AND Права IN (0, 1))
        RETURN;
        
        """;

    /// <summary>Защищает диапазоны предков и явные разрешения до фиксации, затем перепроверяет действующий FullAccess.</summary>
    internal static string MembershipWriteGuard => Actor(true) + """
        SELECT @AuthorizationLock = КодПапкиДокументов
        FROM dbo.ПапкиДокументов WITH (HOLDLOCK);
        SELECT @AuthorizationLock = КодПапкиДокументовОбщегоДоступа
        FROM dbo.ПапкиДокументовОбщийДоступ WITH (HOLDLOCK)
        WHERE КодСотрудника IN (
            SELECT КодСотрудника
            FROM Инвентаризация.dbo.fn_ТекущийСотрудник ());
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументовОбщийДоступ
            WHERE КодСотрудника = @SharedOwner
            AND КодПапкиДокументов = @SharedFolder)
        OR (
            SELECT MAX (Права)
            FROM dbo.vwПапкиДокументовОбщийДоступ
            WHERE КодСотрудника = @SharedOwner
            AND КодПапкиДокументов = @SharedFolder) <> 1
        RETURN;
        
        """;

    internal static string Folders => Actor(false) + """
        ;
        WITH Effective AS (
            SELECT КодПапкиДокументов AS Id, КодСотрудника AS OwnerId, Parent, ПапкаДокументов AS Name, L, MAX (Права) AS Access
            FROM dbo.vwПапкиДокументовОбщийДоступ
            GROUP BY КодПапкиДокументов, КодСотрудника, Parent, ПапкаДокументов, L)
        SELECT TOP (10001) f.Id,
        f.OwnerId,
        CASE WHEN p.Id IS NOT NULL THEN f.Parent
        ELSE NULL
        END AS ParentId,
        f.Name,
        e.Сотрудник AS OwnerName,
        f.L AS SortOrder,
        f.Access
        FROM Effective f
        INNER
        JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = f.OwnerId
        LEFT
        JOIN Effective p ON p.Id = f.Parent
        AND p.OwnerId = f.OwnerId
        ORDER BY f.OwnerId,
        f.L;
        """;

    internal static string Documents(DocumentSort sort) => FolderGuard + $$"""
        ;
        WITH Visible AS (
            SELECT w.КодДокументаВРаботе AS WorkItemId, d.КодДокумента AS DocumentId, t.ТипДокумента AS TypeName, CASE WHEN d.НазваниеДокумента <> '' THEN d.НазваниеДокумента
            ELSE t.ТипДокумента
            END AS Title, d.НомерДокумента AS Number, d.ДатаДокумента AS DocumentDate, d.Описание AS Description, DATEADD (hour,
                @TimeOffsetHours, w.ВремяСообщения) AS MessageAt, CAST (w.Прочитан AS bit) AS IsRead, d.КодИзображенияДокументаОсновного AS MainImageId,
            CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДокумента b
                WHERE b.КодДокумента = d.КодДокумента
                AND b.ТипБазы = 0)
            OR EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДоговоров b
                WHERE b.КодДокумента = d.КодДокумента
                AND b.ТипБазы = 0) THEN N'Б'
            ELSE N''
            END + CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДокумента b
                WHERE b.КодДокумента = d.КодДокумента
                AND b.ТипБазы = 1)
            OR EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДоговоров b
                WHERE b.КодДокумента = d.КодДокумента
                AND b.ТипБазы = 1) THEN N'Р'
            ELSE N''
            END AS AccountingMarks
            FROM dbo.ДокументыВРаботе w
            INNER
            JOIN dbo.vwДокументы d ON d.КодДокумента = w.КодДокумента
            INNER
            JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
            WHERE w.КодСотрудника = @SharedOwner
            AND w.КодПапкиДокументов = @SharedFolder),
        Ordered AS (
            SELECT *, ROW_NUMBER () OVER (
                ORDER BY {{DocumentOrderSql.For(sort, "MessageAt DESC,WorkItemId DESC", true)}}) AS RowNumber
            FROM Visible)
        SELECT ISNULL (o.WorkItemId, 0) AS WorkItemId,
        ISNULL (o.DocumentId, 0) AS DocumentId,
        ISNULL (o.TypeName, '') AS TypeName,
        ISNULL (o.Title, '') AS Title,
        ISNULL (o.Number, '') AS Number,
        o.DocumentDate,
        ISNULL (o.Description, '') AS Description,
        o.MessageAt,
        ISNULL (o.IsRead, 0) AS IsRead,
        o.MainImageId,
        ISNULL (o.AccountingMarks, '') AS AccountingMarks
        FROM (
            SELECT 1 AS Anchor) a
        LEFT
        JOIN Ordered o ON o.RowNumber > @Offset
        AND o.RowNumber <= @EndRow
        ORDER BY o.RowNumber;
        """;

    internal static string Details => FolderGuard + """
        SELECT d.КодДокумента AS DocumentId,
        CASE WHEN d.НазваниеДокумента <> '' THEN d.НазваниеДокумента
        ELSE t.ТипДокумента
        END AS Title,
        t.ТипДокумента AS TypeName,
        d.НомерДокумента AS Number,
        d.ДатаДокумента AS DocumentDate,
        d.Описание AS Description,
        d.Защищен AS Protection,
        d.КодИзображенияДокументаОсновного AS MainImageId,
        d.Сохранено AS SavedAt,
        d.Изменено AS ModifiedAt
        FROM dbo.vwДокументы d
        INNER
        JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
        WHERE d.КодДокумента = @DocumentId
        AND
        """ + " " + MembershipFilter + ";";

}
