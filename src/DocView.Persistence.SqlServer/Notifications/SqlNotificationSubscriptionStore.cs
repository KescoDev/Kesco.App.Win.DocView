using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Сохраняет прежние строки подписок IPv4 и триггеры параметризованными операторами изменения, совместимыми с SQL Server 2008 R2.</summary>
/// <remarks>
/// DataAccess owns connections, transactions, cancellation and errors. Sessions exclusively reserve each endpoint
/// before calling this store and keep it bound through cleanup; the legacy schema has no client ownership token.
/// Condition 14 INSERT intentionally invokes tРегистрацияРассылки_Ins (document usage). UPDATE restores trust
/// without incrementing usage; tРегистрацияРассылки_Upd owns modified time. No DDL/native sender installation/retry.
/// PostgreSQL must implement its own registration mechanism behind INotificationSubscriptionStore.
/// </remarks>
public sealed class SqlNotificationSubscriptionStore(ITransactionalDatabaseExecutor database) : INotificationSubscriptionStore
{
    /// <inheritdoc />
    public Task<NotificationSubscriptionContext?> GetContextAsync(CancellationToken cancellationToken) => Translate(async () =>
    {
        var rows = await database.QueryAsync<NotificationSubscriptionContext>("Notifications.Context", """
            IF (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            RETURN;
            SELECT КодСотрудника AS EmployeeId,
            CONVERT (bit, CASE WHEN OBJECT_ID (N'master.dbo.xp_SendIpMessage') IS NULL THEN 0
                ELSE 1
                END) AS HasSender
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, cancellationToken).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });

    /// <inheritdoc />
    public Task<bool> EnsureAsync(NotificationSubscription subscription, bool newSession, CancellationToken cancellationToken) => Translate(async () =>
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var rows = await database.WriteAsync<int>("Notifications.Ensure", """
            SET NOCOUNT ON;
            DECLARE @Employee int;
            SELECT @Employee = КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
            WHERE SID = SUSER_SID ();
            IF @@ROWCOUNT <> 1
            RETURN;
            IF @Condition = 11
            AND @Parameter <> @Employee
            RETURN;
            IF @Condition = 12
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwПапкиФаксов WITH (HOLDLOCK)
                WHERE КодПапкиФаксов = @Parameter)
            RETURN;
            IF @Condition = 14
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы WITH (HOLDLOCK)
                WHERE КодДокумента = @Parameter)
            RETURN;
            DECLARE @Existing int;
            SELECT @Existing = КодУсловия
            FROM dbo.РегистрацияРассылки WITH (UPDLOCK, HOLDLOCK)
            WHERE IPАдрес = @Address
            AND Порт = @Port;
            IF @NewSession = 1
            DELETE dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port;
            UPDATE dbo.РегистрацияРассылки SET Надёжность = 3
            WHERE IPАдрес = @Address
            AND Порт = @Port
            AND КодУсловия = @Condition
            AND КодПараметра = @Parameter
            AND КодПараметра2 IS NULL;
            IF @@ROWCOUNT = 0
            BEGIN
                DELETE dbo.РегистрацияРассылки
                WHERE IPАдрес = @Address
                AND Порт = @Port;
                INSERT dbo.РегистрацияРассылки (IPАдрес, Порт, Надёжность, КодУсловия, КодПараметра) VALUES (@Address, @Port,
                    3, @Condition, @Parameter);
            END;
            SELECT 1;
            """, new { subscription.Endpoint.Address, subscription.Endpoint.Port, subscription.Condition, subscription.Parameter, NewSession = newSession }, cancellationToken).ConfigureAwait(false);
        return rows.Count == 1 && rows[0] == 1;
    });

    /// <inheritdoc />
    public async Task RemoveAsync(NotificationSubscription subscription, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        await Translate(async () => await database.WriteAsync<int>("Notifications.Remove", """
            SET NOCOUNT ON;
            DELETE dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            AND КодУсловия = @Condition
            AND КодПараметра = @Parameter
            AND КодПараметра2 IS NULL;
            SELECT 1;
            """, new { subscription.Endpoint.Address, subscription.Endpoint.Port, subscription.Condition, subscription.Parameter }, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new NotificationSubscriptionException(error.OperationId.ToString("N")); }
    }
}
