using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL Server 2008 R2-compatible XML batch adapter for own-work edits/end-work; execution belongs to DataAccess.</summary>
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
    {
        try
        {
            var rows = await database.WriteAsync<WorkBatchReceipt>("WorkBatch.Apply", ApplySql, new { request.EmployeeId,
                Documents = EncodeIds(request.DocumentIds), Changes = new XElement("changes", request.Changes.Select(x =>
                    new XElement("f", new XAttribute("id", x.Folder.FolderId ?? 0), new XAttribute("present", x.Present ? 1 : 0)))).ToString(SaveOptions.DisableFormatting),
                request.EndWork, request.ReadMessages }, token).ConfigureAwait(false);
            return rows.SingleOrDefault();
        }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    private static string EncodeIds(IEnumerable<int> ids) => new XElement("docs", ids.Select(x => new XElement("d", new XAttribute("id", x)))).ToString(SaveOptions.DisableFormatting);
    /// <summary>Reads every captured authorized document, including zero placements, without a query per document/folder.</summary>
    internal const string ReadSql = """
        DECLARE @Current int,@Xml xml=CONVERT(xml,@Documents);
        SELECT @Current=КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @@ROWCOUNT<>1 OR @Current<>@EmployeeId RETURN;
        DECLARE @Ids table(Id int PRIMARY KEY);
        INSERT @Ids SELECT n.value('@id','int') FROM @Xml.nodes('/docs/d') AS x(n);
        IF EXISTS(SELECT 1 FROM @Ids i WHERE NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=i.Id)) RETURN;
        SELECT TOP (10001) d.КодДокумента AS DocumentId,
            CASE WHEN d.НазваниеДокумента<>'' THEN d.НазваниеДокумента ELSE t.ТипДокумента END AS Title,
            w.КодДокументаВРаботе AS WorkItemId,w.КодПапкиДокументов AS FolderId,
            CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.vwДокументыНеПрочитаны u WHERE u.КодДокумента=d.КодДокумента AND u.КодСотрудника=@EmployeeId) THEN 1 ELSE 0 END) AS Unread
        FROM @Ids i JOIN dbo.vwДокументы d ON d.КодДокумента=i.Id
        JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=d.КодТипаДокумента
        LEFT JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента=i.Id AND w.КодСотрудника=@EmployeeId
        ORDER BY i.Id,w.КодДокументаВРаботе;
        """;
    /// <summary>Applies additions before removals; root is null. End-work optionally invokes the existing message procedures per document.</summary>
    internal const string ApplySql = """
        SET NOCOUNT ON;
        DECLARE @Current int,@Xml xml=CONVERT(xml,@Documents),@ChangeXml xml=CONVERT(xml,@Changes),@Added int=0,@Removed int=0,@Read int=0,@Lock int;
        SELECT @Current=КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @@ROWCOUNT<>1 OR @Current<>@EmployeeId RETURN;
        DECLARE @Ids table(Id int PRIMARY KEY);
        DECLARE @Folders table(Id int PRIMARY KEY,Present bit);
        INSERT @Ids SELECT n.value('@id','int') FROM @Xml.nodes('/docs/d') AS x(n);
        INSERT @Folders SELECT n.value('@id','int'),n.value('@present','bit') FROM @ChangeXml.nodes('/changes/f') AS x(n);
        IF EXISTS(SELECT 1 FROM @Folders f WHERE f.Id<>0 AND NOT EXISTS(SELECT 1 FROM dbo.vwПапкиДокументов WITH(HOLDLOCK)
            WHERE КодПапкиДокументов=f.Id AND КодСотрудника=@Current)) RETURN;
        IF EXISTS(SELECT 1 FROM @Ids i WHERE NOT EXISTS(SELECT 1 FROM dbo.vwДокументы WITH(HOLDLOCK) WHERE КодДокумента=i.Id)) RETURN;
        SELECT @Lock=w.КодДокументаВРаботе FROM dbo.vwДокументыВРаботе w WITH(UPDLOCK,HOLDLOCK)
            RIGHT JOIN @Ids i ON i.Id=w.КодДокумента AND w.КодСотрудника=@Current;
        IF @EndWork=0
        BEGIN
            INSERT dbo.vwДокументыВРаботе(КодДокумента,КодСотрудника,КодПапкиДокументов)
                SELECT i.Id,@Current,NULLIF(f.Id,0) FROM @Ids i CROSS JOIN @Folders f WHERE f.Present=1
                AND NOT EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w WHERE w.КодДокумента=i.Id AND w.КодСотрудника=@Current
                    AND (w.КодПапкиДокументов=f.Id OR (w.КодПапкиДокументов IS NULL AND f.Id=0)));
            SET @Added=@@ROWCOUNT;
        END;
        DELETE w FROM dbo.vwДокументыВРаботе w JOIN @Ids i ON i.Id=w.КодДокумента WHERE w.КодСотрудника=@Current
            AND (@EndWork=1 OR EXISTS(SELECT 1 FROM @Folders f WHERE f.Present=0 AND
                (w.КодПапкиДокументов=f.Id OR (w.КодПапкиДокументов IS NULL AND f.Id=0))));
        SET @Removed=@@ROWCOUNT;
        IF @EndWork=1 AND @ReadMessages=1
        BEGIN
            DECLARE @Doc int,@Previous int=0,@Min int,@Max int,@Result int;
            DECLARE @Range table(MinId int,MaxId int);
            WHILE 1=1
            BEGIN
                SET @Doc=NULL; SELECT @Doc=MIN(Id) FROM @Ids WHERE Id>@Previous;
                IF @Doc IS NULL BREAK;
                DELETE @Range;
                INSERT @Range EXEC @Result=dbo.sp_СообщенияMinMaxПоДокументуПоСотруднику @Doc,@Current,1;
                IF @Result<>0 BEGIN RAISERROR('Message range unavailable',16,1); RETURN; END;
                SELECT @Min=MinId,@Max=MaxId FROM @Range;
                IF @Min>0 AND @Max>0
                BEGIN
                    EXEC @Result=dbo.sp_СообщенияПрочитать @Current,@Min,@Max,1;
                    IF @Result<>0 BEGIN RAISERROR('Message read failed',16,1); RETURN; END;
                    SET @Read=@Read+1;
                END;
                SET @Previous=@Doc;
            END;
        END;
        SELECT @Added AS Added,@Removed AS Removed,@Read AS ReadDocuments;
        """;
    private sealed record Row(int DocumentId,string Title,int? WorkItemId,int? FolderId,bool Unread);
}
