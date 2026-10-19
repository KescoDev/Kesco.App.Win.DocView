using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Сохранённые запросы через исходное представление текущего оператора и независимые команды сохранения, переименования и удаления.</summary>
/// <remarks>Original Save writes name/employee/XML; Rename writes only name. Conflict deletion precedes Save
/// and follows Rename. Read-only preflight and individual snapshot predicates do not create a multi-command
/// transaction or promise global name uniqueness across legacy clients. DataAccess owns all connections,
/// deadlines and safe diagnostics. Later failure retains earlier effects; no retries/compensation/DDL.</remarks>
public sealed class SqlSavedQueryStore(INonTransactionalDatabaseExecutor database) : ISavedQueryStore
{
    /// <inheritdoc />
    public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => TranslateRead(async () =>
    {
        var rows = await database.QueryAsync<SavedQuerySummary>("SavedQuery.List", """
            ;
            WITH Queries AS (
                SELECT КодЗапроса AS Id, Запрос AS Name, ROW_NUMBER () OVER (
                    ORDER BY Запрос, КодЗапроса) AS RowNumber
                FROM dbo.vwЗапросы
                WHERE КодСотрудника = (
                    SELECT MIN (КодСотрудника)
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()
                    HAVING COUNT (*) = 1))
            SELECT Id,
            Name
            FROM Queries
            WHERE RowNumber > @Offset
            AND RowNumber <= @End
            ORDER BY RowNumber;
            """, new { page.Offset, End = checked(page.Offset + page.Size + 1) }, token).ConfigureAwait(false);
        return new SavedQueryPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });

    /// <inheritdoc />
    public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) => TranslateRead(async () =>
        (await database.QueryAsync<SavedQuerySnapshot>("SavedQuery.Read", """
            SELECT КодЗапроса AS Id,
            Запрос AS Name,
            SUBSTRING (ISNULL (CONVERT (nvarchar (max), [XML]), N''), 1, 262145) AS Xml
            FROM dbo.vwЗапросы
            WHERE КодЗапроса = @Id
            AND КодСотрудника = (
                SELECT MIN (КодСотрудника)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                HAVING COUNT (*) = 1);
            """, new { Id = id }, token).ConfigureAwait(false)).SingleOrDefault());

    /// <inheritdoc />
    public async Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guid operationId = Guid.NewGuid(); bool dispatched = false;
        SavedQueryConfirmedSteps completed = SavedQueryConfirmedSteps.None; int? confirmedSource = null;
        try
        {
            var preflight = await database.QueryAsync<PreflightRow>("SavedQuery.Preflight", Preflight, new
            {
                request.Name,
                request.Xml,
                request.RenameOnly,
                Id = request.Source?.Id ?? 0,
                ExpectedName = request.Source?.Name,
                ExpectedXml = request.Source?.Xml,
                ConfirmedId = request.ConfirmedConflict?.Id,
                ConfirmedName = request.ConfirmedConflict?.Name,
                ConfirmedXml = request.ConfirmedConflict?.Xml
            }, token).ConfigureAwait(false);
            if (preflight.Count != 1) throw new InvalidDataException("Invalid saved-query preflight.");
            var before = preflight[0];
            if (before.Outcome != (int)SavedQueryOutcome.Completed) return Receipt(before);
            if (before.Employee is not > 0) throw new InvalidDataException("Saved-query operator missing.");
            if (!request.RenameOnly && request.ConfirmedConflict is { } old)
            {
                dispatched = true;
                var deletion = await DeleteOriginalAsync(old, token).ConfigureAwait(false);
                if (deletion.Outcome != SavedQueryOutcome.Completed) return deletion;
                completed |= SavedQueryConfirmedSteps.ConflictDeleted;
            }

            dispatched = true;
            var source = await WriteOriginalAsync(request, before.Employee.Value, token).ConfigureAwait(false);
            if (source.Outcome != SavedQueryOutcome.Completed)
            {
                if (completed != SavedQueryConfirmedSteps.None) throw Partial(operationId, completed, confirmedSource);
                return source;
            }
            confirmedSource = source.Id; completed |= SavedQueryConfirmedSteps.SourceWritten;
            if (request.RenameOnly && request.ConfirmedConflict is { } conflict)
            {
                var deletion = await DeleteOriginalAsync(conflict, token).ConfigureAwait(false);
                if (deletion.Outcome != SavedQueryOutcome.Completed) throw Partial(operationId, completed, confirmedSource);
                completed |= SavedQueryConfirmedSteps.ConflictDeleted;
            }
            // Completion of independent commands survives cancellation that arrives after the final response.
            return new(SavedQueryOutcome.Completed, confirmedSource);
        }
        catch (SavedQueryException) { throw; }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { throw new SavedQueryCanceledException(operationId, dispatched, completed, confirmedSource, token); }
        catch (DatabaseFailureException error)
        { throw new SavedQueryException(error.OperationId, error.CommitOutcomeUnknown || completed != SavedQueryConfirmedSteps.None, completed, confirmedSource); }
        catch (Exception)
        { throw new SavedQueryException(operationId, dispatched || completed != SavedQueryConfirmedSteps.None, completed, confirmedSource); }
    }

    /// <inheritdoc />
    public async Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); SavedQueryWrite.Validate(expected);
        Guid operationId = Guid.NewGuid(); bool dispatched = false;
        try
        {
            var current = await ReadAsync(expected.Id, token).ConfigureAwait(false);
            if (current is null) return new(SavedQueryOutcome.Missing);
            if (current != expected) return new(SavedQueryOutcome.Changed);
            dispatched = true; return await DeleteOriginalAsync(expected, token).ConfigureAwait(false);
        }
        catch (SavedQueryException) { throw; }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { throw new SavedQueryCanceledException(operationId, dispatched, SavedQueryConfirmedSteps.None, null, token); }
        catch (DatabaseFailureException error) { throw new SavedQueryException(error.OperationId, error.CommitOutcomeUnknown); }
        catch (Exception) { throw new SavedQueryException(operationId, dispatched); }
    }

    /// <summary>Один исходный DELETE с условием собственной зафиксированной строки; транзакция не охватывает последующее сохранение и переименование.</summary>
    private async Task<SavedQueryReceipt> DeleteOriginalAsync(SavedQuerySnapshot expected, CancellationToken token)
    {
        var rows = await database.ExecuteNonAtomicAsync<WriteRow>("SavedQuery.Delete", Identity + """
            IF @Employee IS NULL
            BEGIN
                SELECT 4 AS Outcome;
                RETURN;
            END;
            IF NOT EXISTS (
                SELECT 1
                FROM vwЗапросы
                WHERE КодЗапроса = @Id)
            BEGIN
                SELECT 3 AS Outcome;
                RETURN;
            END;
            DELETE
            FROM vwЗапросы
            WHERE КодЗапроса = @Id
            AND КодСотрудника = @Employee
            AND CONVERT (varbinary (max), CONVERT (nvarchar (max), Запрос)) = CONVERT (varbinary (max), @Name)
            AND CONVERT (varbinary (max), ISNULL (CONVERT (nvarchar (max), [XML]), N'')) = CONVERT (varbinary (max), @Xml);
            SELECT CASE WHEN @@ROWCOUNT = 1 THEN 0
            ELSE 2
            END AS Outcome,
            @Id AS Id;
            """, expected, token).ConfigureAwait(false);
        return Written(rows);
    }

    /// <summary>Исходный трёхстолбцовый Save с изменением данных и идентификатором либо одностолбцовый Rename; переименование не пишет XML и владельца.</summary>
    private async Task<SavedQueryReceipt> WriteOriginalAsync(SavedQueryWrite request, int employee, CancellationToken token)
    {
        string mutation = request.Source is null ? """
            INSERT vwЗапросы (Запрос, КодСотрудника, [XML]) VALUES (@Name, @Employee, @Xml);
            SET @Id = @@IDENTITY;
            SELECT 0 AS Outcome,
            @Id AS Id;
            """ : """
                UPDATE vwЗапросы SET Запрос = @Name
                """ + (request.RenameOnly ? "" : ",КодСотрудника=@Employee,[XML]=@Xml") + """
             WHERE КодЗапроса=@Id AND КодСотрудника=@Employee AND
              CONVERT(varbinary(max),CONVERT(nvarchar(max),Запрос))=CONVERT(varbinary(max),@ExpectedName) AND
              CONVERT(varbinary(max),ISNULL(CONVERT(nvarchar(max),[XML]),N''))=CONVERT(varbinary(max),@ExpectedXml);
            SELECT CASE WHEN @@ROWCOUNT=1 THEN 0 ELSE 2 END AS Outcome,@Id AS Id;
            """;
        var rows = await database.ExecuteNonAtomicAsync<WriteRow>(request.RenameOnly ? "SavedQuery.Rename" : "SavedQuery.Save", Identity + """
            IF @Employee IS NULL
            OR @Employee <> @CapturedEmployee
            BEGIN
                SELECT 4 AS Outcome;
                RETURN;
            END;
            """ + mutation, new
        {
            request.Name,
            request.Xml,
            Id = request.Source?.Id ?? 0,
            CapturedEmployee = employee,
            ExpectedName = request.Source?.Name,
            ExpectedXml = request.Source?.Xml
        }, token).ConfigureAwait(false);
        return Written(rows);
    }

    private const string Identity = """
        DECLARE @Employee int;
        SELECT @Employee = MIN (КодСотрудника)
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ()
        HAVING COUNT (*) = 1;
        """;

    /// <summary>Исходные наблюдения источника, конфликта и кодировки только для чтения; не упорядочивают серверных писателей и не меняют строки.</summary>
    private static string Preflight => Identity + """
        IF @Employee IS NULL
        BEGIN
            SELECT 4 AS Outcome;
            RETURN;
        END;
        IF DATALENGTH (CONVERT (varchar (max), @Name COLLATE Cyrillic_General_CI_AS)) > 300
        OR CONVERT (varbinary (max), CONVERT (nvarchar (max), CONVERT (varchar (max), @Name COLLATE Cyrillic_General_CI_AS))) <> CONVERT (varbinary (max),
            @Name)
        OR (@RenameOnly = 0
            AND CONVERT (varbinary (max), CONVERT (nvarchar (max), CONVERT (varchar (max), @Xml COLLATE Cyrillic_General_CI_AS))) <> CONVERT (varbinary (max),
                @Xml))
        BEGIN
            SELECT 6 AS Outcome;
            RETURN;
        END;
        IF @Id > 0
        AND NOT EXISTS (
            SELECT 1
            FROM vwЗапросы
            WHERE КодЗапроса = @Id
            AND КодСотрудника = @Employee)
        BEGIN
            SELECT 3 AS Outcome;
            RETURN;
        END;
        IF @Id > 0
        AND NOT EXISTS (
            SELECT 1
            FROM vwЗапросы
            WHERE КодЗапроса = @Id
            AND CONVERT (varbinary (max), CONVERT (nvarchar (max), Запрос)) = CONVERT (varbinary (max), @ExpectedName)
            AND CONVERT (varbinary (max), ISNULL (CONVERT (nvarchar (max), [XML]), N'')) = CONVERT (varbinary (max), @ExpectedXml))
        BEGIN
            SELECT 2 AS Outcome;
            RETURN;
        END;
        DECLARE @Conflict int,
        @Conflicts int;
        SELECT @Conflict = MIN (КодЗапроса),
        @Conflicts = COUNT (*)
        FROM vwЗапросы
        WHERE КодСотрудника = @Employee
        AND Запрос = @Name
        AND КодЗапроса <> @Id;
        IF @Conflicts > 1
        BEGIN
            SELECT 5 AS Outcome;
            RETURN;
        END;
        IF @Conflict IS NOT NULL
        BEGIN
            IF @ConfirmedId <> @Conflict
            OR @ConfirmedId IS NULL
            BEGIN
                SELECT 1 AS Outcome,
                КодЗапроса AS ConflictId,
                Запрос AS ConflictName,
                SUBSTRING (ISNULL (CONVERT (nvarchar (max), [XML]), N''), 1, 262145) AS ConflictXml
                FROM vwЗапросы
                WHERE КодЗапроса = @Conflict;
                RETURN;
            END;
            IF NOT EXISTS (
                SELECT 1
                FROM vwЗапросы
                WHERE КодЗапроса = @Conflict
                AND CONVERT (varbinary (max), CONVERT (nvarchar (max), Запрос)) = CONVERT (varbinary (max), @ConfirmedName)
                AND CONVERT (varbinary (max), ISNULL (CONVERT (nvarchar (max), [XML]), N'')) = CONVERT (varbinary (max),
                    @ConfirmedXml))
            BEGIN
                SELECT 2 AS Outcome;
                RETURN;
            END;
        END;
        ELSE
        IF @ConfirmedId IS NOT NULL
        BEGIN
            SELECT 2 AS Outcome;
            RETURN;
        END;
        SELECT 0 AS Outcome,
        @Employee AS Employee;
        """;

    /// <summary>Частичная ошибка из замкнутого набора с подтверждёнными ранними последствиями без закрытых XML, имён и выведенных новых идентификаторов.</summary>
    private static SavedQueryException Partial(Guid operationId, SavedQueryConfirmedSteps steps, int? sourceId) => new(operationId, true, steps, sourceId);

    /// <summary>Проверяет наблюдаемые идентификатор и результат нормально завершившейся исходной команды; отсутствующий ответ не становится успехом.</summary>
    private static SavedQueryReceipt Written(IReadOnlyList<WriteRow> rows)
    {
        if (rows.Count != 1 || !Enum.IsDefined(typeof(SavedQueryOutcome), rows[0].Outcome) ||
            rows[0].Outcome == (int)SavedQueryOutcome.Completed && rows[0].Id is not > 0)
            throw new InvalidDataException("Invalid original saved-query response.");
        return new((SavedQueryOutcome)rows[0].Outcome, rows[0].Id);
    }

    /// <summary>Сопоставляет один ограниченный конфликт предварительной проверки; чрезмерный XML не разрешает его удаление.</summary>
    private static SavedQueryReceipt Receipt(PreflightRow row)
    {
        if (!Enum.IsDefined(typeof(SavedQueryOutcome), row.Outcome)) throw new InvalidDataException("Invalid query preflight outcome.");
        var conflict = row.ConflictId is { } id ? new SavedQuerySnapshot(id, row.ConflictName!, row.ConflictXml!) : null;
        if (conflict is not null) SavedQueryWrite.Validate(conflict);
        if (row.Outcome == (int)SavedQueryOutcome.NameConflict && conflict is null) throw new InvalidDataException("Query conflict missing.");
        return new((SavedQueryOutcome)row.Outcome, Conflict: conflict);
    }

    /// <summary>Ошибки предварительной проверки и чтения раскрывают только безопасные метаданные; само чтение не отправляет изменения.</summary>
    private static async Task<T> TranslateRead<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new SavedQueryException(error.OperationId, false); }
    }

    /// <summary>Сопоставление предварительной проверки чтением для конкретной ветви; не выходит из поставщика.</summary>
    private sealed class PreflightRow
    {
        public int Outcome { get; set; }
        public int? Employee { get; set; }
        public int? ConflictId { get; set; }
        public string? ConflictName { get; set; }
        public string? ConflictXml { get; set; }
    }
    /// <summary>Наблюдение только для чтения, добавляемое к каждому исходному единичному изменению.</summary>
    private sealed class WriteRow
    {
        public int Outcome { get; set; }
        public int? Id { get; set; }
    }
}
