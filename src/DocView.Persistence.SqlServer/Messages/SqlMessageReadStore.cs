using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Адаптер отметок прочтения SQL 2008 R2 с сохранением прежних диапазонов, доступа, рабочих признаков, аудита и процедур уведомлений.</summary>
/// <remarks>DataAccess owns each write transaction. Authorization rows and the target recipient range are locked before
/// invoking NOLOCK legacy procedures. No DDL, global batch transaction or retry. UDP remains an external, nontransactional effect.</remarks>
public sealed class SqlMessageReadStore(ITransactionalDatabaseExecutor database) : IMessageReadStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken token) => Translate(async () =>
        await database.QueryAsync<int>("MessageRead.Employees", """
            IF (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            RETURN;
            SELECT TOP (257) КодСотрудника
            FROM Инвентаризация.dbo.fn_ТекущийСотрудник ()
            ORDER BY КодСотрудника;
            """, null, token).ConfigureAwait(false));
    /// <inheritdoc />
    public Task<MessageReadOptions> GetOptionsAsync(CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<int?>("MessageRead.Options", """
            SELECT ВремяОтметкиПрочтения
            FROM dbo.vwНастройки
            """, null, token).ConfigureAwait(false);
        return new MessageReadOptions(rows.SingleOrDefault() ?? 5000);
    });
    /// <inheritdoc />
    public Task<MessageReadReceipt?> MarkAsync(int employeeId, int documentId, bool read, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.WriteAsync<MessageReadReceipt>("MessageRead.Mark", MarkSql,
            new { EmployeeId = employeeId, DocumentId = documentId, Read = read }, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.WriteAsync<int>("MessageRead.Replay", ReplaySql,
            new { receipt.EmployeeId, receipt.DocumentId, receipt.MinMessageId, receipt.MaxMessageId, Read = read }, token).ConfigureAwait(false);
        return rows.Count == 1 && rows[0] == 1;
    });
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentWorkException(error.OperationId.ToString("N")); }
    }
    // Lock order matches end-work: authorization, document, work memberships, then message/recipient records.
    private const string Authorize = WorkAuthorizationSql.Write + """
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы WITH (HOLDLOCK)
            WHERE КодДокумента = @DocumentId)
        RETURN;
        DECLARE @Lock int;
        SELECT @Lock = КодДокументаВРаботе
        FROM dbo.ДокументыВРаботе WITH (UPDLOCK, HOLDLOCK)
        WHERE КодДокумента = @DocumentId
        AND КодСотрудника = @EmployeeId;
        SELECT @Lock = p.КодСообщения
        FROM dbo.Сообщения m WITH (HOLDLOCK)
        JOIN dbo.ПолучателиСообщений p WITH (UPDLOCK, HOLDLOCK) ON p.КодСообщения = m.КодСообщения
        WHERE m.КодДокумента = @DocumentId
        AND p.КодСотрудникаПолучателя = @EmployeeId;
        
        """;
    private const string MarkSql = Authorize + """
        SET NOCOUNT ON;
        DECLARE @Range table (MinId int, MaxId int);
        DECLARE @Result int,
        @Min int,
        @Max int,
        @Start int;
        INSERT @Range
        EXEC @Result = dbo.sp_СообщенияMinMaxПоДокументуПоСотруднику @DocumentId,
        @EmployeeId,
        @Read;
        IF @Result <> 0
        BEGIN
            RAISERROR ('Message range unavailable', 16, 1);
            RETURN;
        END;
        SELECT @Min = MinId,
        @Max = MaxId
        FROM @Range;
        IF @Min IS NULL
        OR @Max IS NULL
        RETURN;
        SET @Start = CASE WHEN @Read = 1 THEN @Min
        ELSE @Max
        END;
        EXEC @Result = dbo.sp_СообщенияПрочитать @EmployeeId,
        @Start,
        @Max,
        @Read;
        IF @Result <> 0
        BEGIN
            RAISERROR ('Message mark failed', 16, 1);
            RETURN;
        END;
        SELECT @EmployeeId AS EmployeeId,
        @DocumentId AS DocumentId,
        @Min AS MinMessageId,
        @Max AS MaxMessageId,
        CONVERT (bit, @Read) AS WasRead;
        """;
    private const string ReplaySql = Authorize + """
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.Сообщения m
            JOIN dbo.ПолучателиСообщений p ON p.КодСообщения = m.КодСообщения
            WHERE m.КодСообщения = @MaxMessageId
            AND m.КодДокумента = @DocumentId
            AND p.КодСотрудникаПолучателя = @EmployeeId
            AND p.КодСообщенияОсновного IS NULL)
        RETURN;
        DECLARE @Result int;
        EXEC @Result = dbo.sp_СообщенияПрочитать @EmployeeId,
        @MinMessageId,
        @MaxMessageId,
        @Read;
        IF @Result <> 0
        BEGIN
            RAISERROR ('Message replay failed', 16, 1);
            RETURN;
        END;
        SELECT 1;
        """;
}
