using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Own saved queries through existing vwЗапросы; DataAccess owns every connection, reader and transaction.</summary>
/// <remarks>SQL2008R2 ROW_NUMBER/OUTPUT/XML-safe scalar parameters only. Locks the current employee row to
/// serialize new-client writes, plus source/conflict rows. Legacy clients do not share the full protocol;
/// optimistic exact snapshots prevent blind overwrites. Name/XML are not logged. No DDL or security changes.</remarks>
public sealed class SqlSavedQueryStore(ITransactionalDatabaseExecutor database) : ISavedQueryStore
{
    /// <inheritdoc />
    public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<SavedQuerySummary>("SavedQuery.List", """
            ;WITH Queries AS(SELECT КодЗапроса AS Id,Запрос AS Name,
              ROW_NUMBER() OVER(ORDER BY Запрос,КодЗапроса) AS RowNumber FROM dbo.vwЗапросы
              WHERE КодСотрудника=(SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники
                WHERE SID=SUSER_SID() HAVING COUNT(*)=1))
            SELECT Id,Name FROM Queries WHERE RowNumber>@Offset AND RowNumber<=@End ORDER BY RowNumber;
            """, new { page.Offset, End = checked(page.Offset + page.Size + 1) }, token).ConfigureAwait(false);
        return new SavedQueryPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) => Translate(async () =>
        (await database.QueryAsync<SavedQuerySnapshot>("SavedQuery.Read", """
            SELECT КодЗапроса AS Id,Запрос AS Name,
              SUBSTRING(ISNULL(CONVERT(nvarchar(max),[XML]),N''),1,262145) AS Xml
            FROM dbo.vwЗапросы WHERE КодЗапроса=@Id AND КодСотрудника=(SELECT MIN(КодСотрудника)
              FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() HAVING COUNT(*)=1);
            """, new { Id = id }, token).ConfigureAwait(false)).SingleOrDefault());

    /// <inheritdoc />
    public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.WriteAsync<MutationRow>("SavedQuery.Save", Identity + """
            IF @Employee IS NULL BEGIN SELECT 4 AS Outcome; RETURN; END;
            IF DATALENGTH(CONVERT(varchar(max),@Name COLLATE Cyrillic_General_CI_AS))>300 OR
              CONVERT(varbinary(max),CONVERT(nvarchar(max),CONVERT(varchar(max),@Name COLLATE Cyrillic_General_CI_AS)))<>CONVERT(varbinary(max),@Name) OR
              CONVERT(varbinary(max),CONVERT(nvarchar(max),CONVERT(varchar(max),@Xml COLLATE Cyrillic_General_CI_AS)))<>CONVERT(varbinary(max),@Xml)
              BEGIN SELECT 6 AS Outcome; RETURN; END;
            IF @Id>0 AND NOT EXISTS(SELECT 1 FROM dbo.vwЗапросы WITH(UPDLOCK,HOLDLOCK) WHERE КодЗапроса=@Id AND КодСотрудника=@Employee)
              BEGIN SELECT 3 AS Outcome; RETURN; END;
            IF @Id>0 AND NOT EXISTS(SELECT 1 FROM dbo.vwЗапросы WHERE КодЗапроса=@Id AND
              CONVERT(varbinary(max),CONVERT(nvarchar(max),Запрос))=CONVERT(varbinary(max),@ExpectedName) AND
              CONVERT(varbinary(max),ISNULL(CONVERT(nvarchar(max),[XML]),N''))=CONVERT(varbinary(max),@ExpectedXml))
              BEGIN SELECT 2 AS Outcome; RETURN; END;
            DECLARE @Conflict int,@Conflicts int;
            SELECT @Conflict=MIN(КодЗапроса),@Conflicts=COUNT(*) FROM dbo.vwЗапросы WITH(UPDLOCK,HOLDLOCK)
              WHERE КодСотрудника=@Employee AND Запрос=@Name AND КодЗапроса<>@Id;
            IF @Conflicts>1 BEGIN SELECT 5 AS Outcome; RETURN; END;
            IF @Conflict IS NOT NULL
            BEGIN
              IF @ConfirmedId<>@Conflict OR @ConfirmedId IS NULL
              BEGIN
                SELECT 1 AS Outcome,КодЗапроса AS ConflictId,Запрос AS ConflictName,
                  SUBSTRING(ISNULL(CONVERT(nvarchar(max),[XML]),N''),1,262145) AS ConflictXml
                FROM dbo.vwЗапросы WHERE КодЗапроса=@Conflict; RETURN;
              END;
              IF NOT EXISTS(SELECT 1 FROM dbo.vwЗапросы WHERE КодЗапроса=@Conflict AND
                CONVERT(varbinary(max),CONVERT(nvarchar(max),Запрос))=CONVERT(varbinary(max),@ConfirmedName) AND
                CONVERT(varbinary(max),ISNULL(CONVERT(nvarchar(max),[XML]),N''))=CONVERT(varbinary(max),@ConfirmedXml))
                BEGIN SELECT 2 AS Outcome; RETURN; END;
              DELETE dbo.vwЗапросы WHERE КодЗапроса=@Conflict AND КодСотрудника=@Employee;
            END;
            ELSE IF @ConfirmedId IS NOT NULL BEGIN SELECT 2 AS Outcome; RETURN; END;
            IF @Id>0
              UPDATE dbo.vwЗапросы SET Запрос=@Name,[XML]=@Xml WHERE КодЗапроса=@Id AND КодСотрудника=@Employee;
            ELSE
            BEGIN
              DECLARE @New TABLE(Id int);
              INSERT dbo.vwЗапросы(Запрос,КодСотрудника,[XML]) OUTPUT inserted.КодЗапроса INTO @New VALUES(@Name,@Employee,@Xml);
              SELECT @Id=Id FROM @New;
            END;
            SELECT 0 AS Outcome,@Id AS Id;
            """, new { request.Name, request.Xml, Id = request.Source?.Id ?? 0,
                ExpectedName = request.Source?.Name, ExpectedXml = request.Source?.Xml,
                ConfirmedId = request.ConfirmedConflict?.Id, ConfirmedName = request.ConfirmedConflict?.Name,
                ConfirmedXml = request.ConfirmedConflict?.Xml }, token).ConfigureAwait(false);
        return Receipt(rows.Single());
    });
    /// <inheritdoc />
    public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.WriteAsync<MutationRow>("SavedQuery.Delete", Identity + """
            IF @Employee IS NULL BEGIN SELECT 4 AS Outcome; RETURN; END;
            IF NOT EXISTS(SELECT 1 FROM dbo.vwЗапросы WITH(UPDLOCK,HOLDLOCK) WHERE КодЗапроса=@Id AND КодСотрудника=@Employee)
              BEGIN SELECT 3 AS Outcome; RETURN; END;
            IF NOT EXISTS(SELECT 1 FROM dbo.vwЗапросы WHERE КодЗапроса=@Id AND
              CONVERT(varbinary(max),CONVERT(nvarchar(max),Запрос))=CONVERT(varbinary(max),@Name) AND
              CONVERT(varbinary(max),ISNULL(CONVERT(nvarchar(max),[XML]),N''))=CONVERT(varbinary(max),@Xml))
              BEGIN SELECT 2 AS Outcome; RETURN; END;
            DELETE dbo.vwЗапросы WHERE КодЗапроса=@Id AND КодСотрудника=@Employee;
            SELECT 0 AS Outcome,@Id AS Id;
            """, expected, token).ConfigureAwait(false);
        return Receipt(rows.Single());
    });
    private const string Identity = """
        DECLARE @Employee int;
        SELECT @Employee=MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WITH(UPDLOCK,HOLDLOCK)
          WHERE SID=SUSER_SID() HAVING COUNT(*)=1;
        """;
    /// <summary>Maps one bounded outcome; an oversized conflict cannot authorize overwrite.</summary>
    private static SavedQueryReceipt Receipt(MutationRow row)
    {
        if (!Enum.IsDefined(typeof(SavedQueryOutcome), row.Outcome)) throw new InvalidDataException("Invalid query mutation outcome.");
        var conflict = row.ConflictId is { } id ? new SavedQuerySnapshot(id, row.ConflictName!, row.ConflictXml!) : null;
        if (conflict?.Xml.Length > 262144) throw new InvalidDataException("Conflicting query exceeds editor capacity.");
        return new((SavedQueryOutcome)row.Outcome, row.Id, conflict);
    }
    /// <summary>Preserves uncertain-commit information while preventing SQL/provider data reaching Presentation.</summary>
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new SavedQueryException(error.OperationId, error.CommitOutcomeUnknown); }
    }
    /// <summary>Mutable mapping accommodates branch-specific result columns; no SQL row escapes the provider.</summary>
    private sealed class MutationRow
    {
        public int Outcome { get; set; }
        public int? Id { get; set; }
        public int? ConflictId { get; set; }
        public string? ConflictName { get; set; }
        public string? ConflictXml { get; set; }
    }
}
