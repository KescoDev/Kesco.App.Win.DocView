using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2-compatible implementation of current-operator found sets and DIV-007 atomic replacement.</summary>
/// <remarks>DataAccess owns every connection/transaction. One locked employee row serializes new-client mutations
/// even when the found set is empty. Legacy clients do not share that protocol: cross-client concurrency still needs
/// production validation. Existing views/INSTEAD OF INSERT retain SID authorization and deduplication; no DDL.
/// Candidate IDs are XML parameters, not interpolated SQL. Stored results stay in SQL; only one count/page is materialized.</remarks>
public sealed class SqlFoundSearchStore(ITransactionalDatabaseExecutor database) : IFoundSearchStore
{
    /// <inheritdoc />
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token) => Translate<FoundSearchReceipt?>(async () =>
    {
        string xml = new XElement("ids", request.DocumentIds.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
        var rows = await database.WriteAsync<int>("Found.Search", """
            DECLARE @Employee int;
            SELECT @Employee=MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WITH(UPDLOCK,HOLDLOCK)
                WHERE SID=SUSER_SID() HAVING COUNT(*)=1;
            IF @Employee IS NULL RETURN;
            DECLARE @Input xml=CONVERT(xml,@Ids);
            DECLARE @Matches TABLE(Id int PRIMARY KEY);
            INSERT @Matches(Id) SELECT DISTINCT d.КодДокумента FROM dbo.vwДокументы d
                JOIN @Input.nodes('/ids/id') x(n) ON d.КодДокумента=x.n.value('.','int');
            IF @Mode=0
                DELETE dbo.vwДокументыНайденные WHERE КодСотрудника=@Employee;
            ELSE IF @Mode=1
                DELETE f FROM dbo.vwДокументыНайденные f WHERE f.КодСотрудника=@Employee
                    AND NOT EXISTS(SELECT 1 FROM @Matches m WHERE m.Id=f.КодДокумента);
            IF @Mode IN (0,2)
                INSERT dbo.vwДокументыНайденные(КодДокумента)
                    SELECT m.Id FROM @Matches m WHERE NOT EXISTS(
                        SELECT 1 FROM dbo.vwДокументыНайденные f WHERE f.КодСотрудника=@Employee AND f.КодДокумента=m.Id);
            SELECT COUNT(*) FROM dbo.vwДокументыНайденные WHERE КодСотрудника=@Employee;
            """, new { Ids = xml, Mode = (int)request.Mode }, token).ConfigureAwait(false);
        return rows.Count == 0 ? null : new(rows.Single());
    });

    /// <inheritdoc />
    public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<FoundDocument>("Found.Read", """
            ;WITH Found AS (
                SELECT КодДокумента AS DocumentId,
                    CASE WHEN ISNULL(НазваниеДокумента,'')='' THEN ТипДокумента ELSE НазваниеДокумента END AS Title,
                    ТипДокумента AS TypeName,НомерДокумента AS Number,ДатаДокумента AS DocumentDate,
                    ROW_NUMBER() OVER(ORDER BY КодДокумента) AS RowNumber
                FROM dbo.vwДокументыНайденныеСписок)
            SELECT DocumentId,Title,TypeName,Number,DocumentDate FROM Found
                WHERE RowNumber>@Offset AND RowNumber<=@End ORDER BY RowNumber;
            """, new { page.Offset, End = page.Offset + page.Size + 1 }, token).ConfigureAwait(false);
        return new FoundDocumentPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });

    /// <summary>Preserves the executor's uncertain-commit flag while keeping provider exceptions out of presentation.</summary>
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new FoundSearchException(error.OperationId, error.CommitOutcomeUnknown); }
    }
}
