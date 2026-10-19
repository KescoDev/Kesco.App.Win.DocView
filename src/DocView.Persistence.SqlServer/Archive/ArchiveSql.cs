namespace DocView.Persistence.SqlServer;

/// <summary>Контракты чтения, совместимые с SQL Server 2008 R2 и прослеженные до FolderDALC и DocumentDALC прежней реализации.</summary>
/// <remarks>Normal Work visibility stays in legacy views/functions. Incoming shared memberships use the separate
/// SharedFolderSql provider with independent shared-grant and document guards; they never broaden this Work contract.</remarks>
internal static class ArchiveSql
{
    // Exact legacy counter semantics differ from the work-list union of current employees' rights.
    internal const string Counters = """
        DECLARE @Counts table (EmployeeId int, FolderId int, Name varchar (max), Total int, Unread int, ParentId int);
        INSERT @Counts
        EXEC dbo.sp_ПапкиДокументовНепрочитано;
        SELECT TOP (10001) EmployeeId,
        FolderId,
        ISNULL (Total, 0) AS Total,
        ISNULL (Unread, 0) AS Unread
        FROM @Counts;
        """;
    internal const string Employees = """
        SELECT e.КодСотрудника AS Id,
        e.Сотрудник AS Name,
        CAST (CASE WHEN e.SID = SUSER_SID ()
            AND (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) = 1 THEN 1
            ELSE 0
            END AS bit) AS CanManageFolders
        FROM Инвентаризация.dbo.Сотрудники e
        WHERE e.КодСотрудника IN (
            SELECT КодСотрудника
            FROM Инвентаризация.dbo.fn_ТекущийСотрудник ())
        ORDER BY e.КодСотрудника;
        """;

    internal const string Folders = """
        SELECT TOP (10001) КодПапкиДокументов AS Id,
        КодСотрудника AS EmployeeId,
        Parent AS ParentId,
        ПапкаДокументов AS Name,
        L AS SortOrder
        FROM dbo.vwПапкиДокументов
        ORDER BY КодСотрудника,
        L;
        """;

    // ROW_NUMBER works on SQL Server 2008 R2. Work-item ID makes ties stable across pages.
    internal static string Documents => DocumentsFor(DocView.Domain.DocumentSort.Default);

    /// <summary>Сортирует всё разрешённое представление до ограниченного разбиения на страницы SQL 2008 R2.</summary>
    internal static string DocumentsFor(DocView.Domain.DocumentSort sort) => $$"""
        ;
        WITH Visible AS (
            SELECT w.КодДокументаВРаботе AS WorkItemId, w.КодДокумента AS DocumentId, w.ТипДокумента AS TypeName, CASE WHEN w.НазваниеДокумента <> '' THEN w.НазваниеДокумента
            ELSE w.ТипДокумента
            END AS Title, w.НомерДокумента AS Number, w.ДатаДокумента AS DocumentDate, w.Описание AS Description, DATEADD (hour,
                @TimeOffsetHours, w.Сообщение) AS MessageAt, CAST (CASE WHEN w.Прочитан = 0 THEN 0
                ELSE 1
                END AS bit) AS IsRead, w.КодИзображенияДокументаОсновного AS MainImageId, CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДокумента b
                WHERE b.КодДокумента = w.КодДокумента
                AND b.ТипБазы = 0)
            OR EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДоговоров b
                WHERE b.КодДокумента = w.КодДокумента
                AND b.ТипБазы = 0) THEN N'Б'
            ELSE N''
            END + CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДокумента b
                WHERE b.КодДокумента = w.КодДокумента
                AND b.ТипБазы = 1)
            OR EXISTS (
                SELECT 1
                FROM dbo.БухПараметрыДоговоров b
                WHERE b.КодДокумента = w.КодДокумента
                AND b.ТипБазы = 1) THEN N'Р'
            ELSE N''
            END AS AccountingMarks
            FROM dbo.vwДокументыВРаботеСообщения w
            WHERE w.КодСотрудника = @EmployeeId
            AND ((@FolderId IS NULL
                    AND w.КодПапкиДокументов IS NULL)
                OR w.КодПапкиДокументов = @FolderId)),
        Ordered AS (
            SELECT *, ROW_NUMBER () OVER (
                ORDER BY {{DocumentOrderSql.For(sort,"MessageAt DESC,WorkItemId DESC",true)}}) AS RowNumber
            FROM Visible)
        SELECT WorkItemId,
        DocumentId,
        TypeName,
        Title,
        Number,
        DocumentDate,
        Description,
        MessageAt,
        IsRead,
        MainImageId,
        AccountingMarks
        FROM Ordered
        WHERE RowNumber > @Offset
        AND RowNumber <= @EndRow
        ORDER BY RowNumber;
        """;
    internal const string Details = """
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
        AND EXISTS (
            SELECT 1
            FROM dbo.vwДокументыВРаботе w
            WHERE w.КодДокумента = d.КодДокумента
            AND w.КодСотрудника = @EmployeeId
            AND ((@FolderId IS NULL
                    AND w.КодПапкиДокументов IS NULL)
                OR w.КодПапкиДокументов = @FolderId));
        """;
}
