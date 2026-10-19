using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Совместимый с SQL Server 2008 R2 адаптер XML-наборов разрешённых рабочих правок и завершения работы; выполнением владеет DataAccess.</summary>
/// <remarks>One transaction rechecks all access and locks membership ranges. No DDL or automatic retry.
/// Existing message procedures retain authorization/audit/UDP contracts; external UDP is not transactional.
/// Input is typed, bounded by Application and encoded as XML parameters, never SQL text. Runtime verified on SQL 2022 only.</remarks>
public sealed class SqlWorkBatchStore(ITransactionalDatabaseExecutor database) : IWorkBatchStore
{
    /// <inheritdoc />
    public async Task<WorkBatchSnapshot?> ReadBatchAsync(int employeeId, IReadOnlyList<int> documentIds, CancellationToken token)
    {
        try
        {
            var rows = await database.QueryAsync<Row>("WorkBatch.Read", ReadSql, new { EmployeeId = employeeId, Documents = EncodeIds(documentIds) }, token).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            return new(rows.GroupBy(x => x.DocumentId).Select(g => new DocumentWorkState(g.Key, g.First().Title, employeeId,
                g.Where(x => x.WorkItemId.HasValue).Select(x => new WorkPlacement(x.WorkItemId!.Value, new(employeeId, x.FolderId))).ToArray())).ToArray(),
                rows.Where(x => x.Unread).Select(x => x.DocumentId).Distinct().ToArray());
        }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    /// <inheritdoc />
    public async Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken token)
        => await ApplyCoreAsync(request.EmployeeId, request.DocumentIds,
            request.DocumentIds.SelectMany(id => request.Changes.Select(c => new WorkMembershipChange(id, c.Folder, c.Present))).ToArray(),
            request.EndWork, request.ReadMessages, token).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
        => ApplyCoreAsync(changes[0].Folder.EmployeeId, changes.Select(x => x.DocumentId).Distinct().Order().ToArray(), changes, false, false, token);

    /// <summary>Использует единый транзакционный путь пользовательских правок и повтора точных пар истории; снимки фиксируются после проверки доступа и диапазонных блокировок.</summary>
    private async Task<WorkBatchReceipt?> ApplyCoreAsync(int employeeId, IReadOnlyList<int> ids,
        IReadOnlyList<WorkMembershipChange> changes, bool endWork, bool readMessages, CancellationToken token)
    {
        try
        {
            var rows = await database.WriteAsync<ReceiptRow>("WorkBatch.Apply", ApplySql, new { EmployeeId = employeeId,
                Documents = EncodeIds(ids), Changes = new XElement("changes", changes.Select(x =>
                    new XElement("f", new XAttribute("doc", x.DocumentId), new XAttribute("id", x.Folder.FolderId ?? 0), new XAttribute("present", x.Present ? 1 : 0)))).ToString(SaveOptions.DisableFormatting),
                EndWork = endWork, ReadMessages = readMessages }, token).ConfigureAwait(false);
            return rows.Count == 0 ? null : new(rows[0].Added, rows[0].Removed, rows[0].ReadDocuments)
            { Changes = rows.Where(x => x.DocumentId.HasValue).Select(x => new WorkMembershipChange(x.DocumentId!.Value, new(employeeId, x.FolderId), x.Present!.Value)).ToArray() };
        }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    private static string EncodeIds(IEnumerable<int> ids) => new XElement("docs", ids.Select(x => new XElement("d", new XAttribute("id", x)))).ToString(SaveOptions.DisableFormatting);
    /// <summary>Читает каждый зафиксированный разрешённый документ, включая отсутствие размещений, без запроса на каждую пару документа и папки.</summary>
    internal const string ReadSql = WorkAuthorizationSql.Read + """
        DECLARE @Xml xml = CONVERT (xml, @Documents);
        DECLARE @Ids table (Id int PRIMARY KEY);
        INSERT @Ids
        SELECT n.value ('@id', 'int')
        FROM @Xml.nodes ('/docs/d') AS x (n);
        IF EXISTS (
            SELECT 1
            FROM @Ids i
            WHERE NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = i.Id))
        RETURN;
        SELECT TOP (10001) d.КодДокумента AS DocumentId,
        CASE WHEN d.НазваниеДокумента <> '' THEN d.НазваниеДокумента
        ELSE t.ТипДокумента
        END AS Title,
        w.КодДокументаВРаботе AS WorkItemId,
        w.КодПапкиДокументов AS FolderId,
        CONVERT (bit, CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.vwДокументыНеПрочитаны u
                WHERE u.КодДокумента = d.КодДокумента
                AND u.КодСотрудника = @EmployeeId) THEN 1
            ELSE 0
            END) AS Unread
        FROM @Ids i
        JOIN dbo.vwДокументы d ON d.КодДокумента = i.Id
        JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
        LEFT
        JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента = i.Id
        AND w.КодСотрудника = @EmployeeId
        ORDER BY i.Id,
        w.КодДокументаВРаботе;
        """;
    /// <summary>Применяет добавления перед удалениями; корень обозначается null. Завершение работы при необходимости вызывает существующие процедуры сообщений для каждого документа.</summary>
    internal const string ApplySql = WorkAuthorizationSql.Write + """
        SET NOCOUNT ON;
        DECLARE @Xml xml = CONVERT (xml, @Documents),
        @ChangeXml xml = CONVERT (xml, @Changes),
        @Added int = 0,
        @Removed int = 0,
        @Read int = 0,
        @Lock int;
        DECLARE @Ids table (Id int PRIMARY KEY);
        DECLARE @Targets table (Doc int, Id int, Present bit, PRIMARY KEY (Doc, Id));
        DECLARE @Before table (Doc int, Id int, PRIMARY KEY (Doc, Id));
        DECLARE @After table (Doc int, Id int, PRIMARY KEY (Doc, Id));
        INSERT @Ids
        SELECT n.value ('@id', 'int')
        FROM @Xml.nodes ('/docs/d') AS x (n);
        INSERT @Targets
        SELECT n.value ('@doc', 'int'),
        n.value ('@id', 'int'),
        n.value ('@present', 'bit')
        FROM @ChangeXml.nodes ('/changes/f') AS x (n);
        IF EXISTS (
            SELECT 1
            FROM @Targets f
            WHERE f.Id <> 0
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwПапкиДокументов WITH (HOLDLOCK)
                WHERE КодПапкиДокументов = f.Id
                AND КодСотрудника = @EmployeeId))
        RETURN;
        IF EXISTS (
            SELECT 1
            FROM @Ids i
            WHERE NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы WITH (HOLDLOCK)
                WHERE КодДокумента = i.Id))
        RETURN;
        SELECT @Lock = w.КодДокументаВРаботе
        FROM dbo.vwДокументыВРаботе w WITH (UPDLOCK, HOLDLOCK)
        RIGHT
        JOIN @Ids i ON i.Id = w.КодДокумента
        AND w.КодСотрудника = @EmployeeId;
        INSERT @Before
        SELECT w.КодДокумента,
        ISNULL (w.КодПапкиДокументов, 0)
        FROM dbo.vwДокументыВРаботе w
        JOIN @Ids i ON i.Id = w.КодДокумента
        WHERE w.КодСотрудника = @EmployeeId;
        IF (
            SELECT COUNT (*)
            FROM @Before) > 10000
        BEGIN
            RAISERROR ('Work history capacity exceeded', 16, 1);
            RETURN;
        END;
        IF @EndWork = 0
        BEGIN
            INSERT dbo.vwДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов)
            SELECT f.Doc,
            @EmployeeId,
            NULLIF (f.Id, 0)
            FROM @Targets f
            WHERE f.Present = 1
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументыВРаботе w
                WHERE w.КодДокумента = f.Doc
                AND w.КодСотрудника = @EmployeeId
                AND (w.КодПапкиДокументов = f.Id
                    OR (w.КодПапкиДокументов IS NULL
                        AND f.Id = 0)));
            SET @Added = @@ROWCOUNT;
        END;
        DELETE w
        FROM dbo.vwДокументыВРаботе w
        JOIN @Ids i ON i.Id = w.КодДокумента
        WHERE w.КодСотрудника = @EmployeeId
        AND (@EndWork = 1
            OR EXISTS (
                SELECT 1
                FROM @Targets f
                WHERE f.Doc = w.КодДокумента
                AND f.Present = 0
                AND (w.КодПапкиДокументов = f.Id
                    OR (w.КодПапкиДокументов IS NULL
                        AND f.Id = 0))));
        SET @Removed = @@ROWCOUNT;
        IF @EndWork = 1
        AND @ReadMessages = 1
        BEGIN
            DECLARE @Doc int,
            @Previous int = 0,
            @Min int,
            @Max int,
            @Result int;
            DECLARE @Range table (MinId int, MaxId int);
            WHILE 1 = 1
            BEGIN
                SET @Doc = NULL;
                SELECT @Doc = MIN (Id)
                FROM @Ids
                WHERE Id > @Previous;
                IF @Doc IS NULL BREAK;
                DELETE @Range;
                INSERT @Range
                EXEC @Result = dbo.sp_СообщенияMinMaxПоДокументуПоСотруднику @Doc,
                @EmployeeId,
                1;
                IF @Result <> 0
                BEGIN
                    RAISERROR ('Message range unavailable', 16, 1);
                    RETURN;
                END;
                SELECT @Min = MinId,
                @Max = MaxId
                FROM @Range;
                IF @Min > 0
                AND @Max > 0
                BEGIN
                    EXEC @Result = dbo.sp_СообщенияПрочитать @EmployeeId,
                    @Min,
                    @Max,
                    1;
                    IF @Result <> 0
                    BEGIN
                        RAISERROR ('Message read failed', 16, 1);
                        RETURN;
                    END;
                    SET @Read = @Read + 1;
                END;
                SET @Previous = @Doc;
            END;
        END;
        INSERT @After
        SELECT w.КодДокумента,
        ISNULL (w.КодПапкиДокументов, 0)
        FROM dbo.vwДокументыВРаботе w
        JOIN @Ids i ON i.Id = w.КодДокумента
        WHERE w.КодСотрудника = @EmployeeId;
        DECLARE @Delta table (Doc int, Id int, Present bit);
        INSERT @Delta
        SELECT a.Doc,
        a.Id,
        1
        FROM @After a
        WHERE NOT EXISTS (
            SELECT 1
            FROM @Before b
            WHERE b.Doc = a.Doc
            AND b.Id = a.Id)
        UNION ALL
        SELECT b.Doc,
        b.Id,
        0
        FROM @Before b
        WHERE NOT EXISTS (
            SELECT 1
            FROM @After a
            WHERE a.Doc = b.Doc
            AND a.Id = b.Id);
        IF (
            SELECT COUNT (*)
            FROM @Delta) > 10000
        BEGIN
            RAISERROR ('Work history capacity exceeded', 16, 1);
            RETURN;
        END;
        SELECT @Added = COUNT (*)
        FROM @Delta
        WHERE Present = 1;
        SELECT @Removed = COUNT (*)
        FROM @Delta
        WHERE Present = 0;
        SELECT @Added AS Added,
        @Removed AS Removed,
        @Read AS ReadDocuments,
        d.Doc AS DocumentId,
        NULLIF (d.Id, 0) AS FolderId,
        d.Present
        FROM (
            SELECT 1 AS Anchor) a
        LEFT
        JOIN @Delta d ON 1 = 1
        ORDER BY d.Doc,
        d.Id;
        """;
    private sealed record ReceiptRow(int Added,int Removed,int ReadDocuments,int? DocumentId,int? FolderId,bool? Present);
    private sealed record Row(int DocumentId,string Title,int? WorkItemId,int? FolderId,bool Unread);
}
