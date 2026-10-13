using System.Net;
using DocView.Application;
using DocView.DataAccess;
using System.Data;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Existing registration/usage trigger behavior in rollback-only fixtures; never invokes the absent native UDP sender.</summary>
[Collection("SQL stand")]
public sealed class NotificationSubscriptionSqlStandTests
{
    [SqlStandFact]
    public async Task ProductionExecutorRollsBackRegistrationAndUsageWhenBatchFailsAfterInsert()
    {
        var db = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(db);
        await using var socket = Socket(); var before = await db.QueryAsync<int>("Test.UsageBefore", UsageSql, null, default);
        var failing = new SqlNotificationSubscriptionStore(new FailingWrite(db));
        await Assert.ThrowsAsync<NotificationSubscriptionException>(() => failing.EnsureAsync(new(socket.Endpoint, 14, 125), true, default));
        Assert.Equal(before, await db.QueryAsync<int>("Test.UsageAfter", UsageSql, null, default));
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.Rollback", """
            SELECT COUNT (*)
            FROM dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint, default)));
    }
    [SqlStandFact]
    public async Task RegisterRenewRecreateAndCloseKeepOriginalUsageEffects()
    {
        await using var socket = Socket(); await using var db = await CreateFixture(); var store = new SqlNotificationSubscriptionStore(db);
        var request = new NotificationSubscription(socket.Endpoint, 14, 125);
        int before = await Usage(db);
        Assert.True(await store.EnsureAsync(request, true, default)); Assert.Equal(before + 1, await Usage(db));
        await db.ExecuteAsync("""
            UPDATE dbo.РегистрацияРассылки SET Надёжность = 1
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint);
        Assert.True(await store.EnsureAsync(request, false, default)); Assert.Equal(before + 1, await Usage(db));
        Assert.Equal(3, Assert.Single(await db.QueryAsync<int>("Test.Trust", """
            SELECT CONVERT (int, Надёжность)
            FROM dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint, default)));
        await db.ExecuteAsync("""
            DELETE dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint);
        Assert.True(await store.EnsureAsync(request, false, default)); Assert.Equal(before + 2, await Usage(db));
        await store.RemoveAsync(request, default);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.Removed", """
            SELECT COUNT (*)
            FROM dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint, default)));
    }

    [SqlStandFact]
    public async Task OperatorAndDocumentAuthorizationRejectBeforeReplacingExistingRow()
    {
        await using var socket = Socket(); await using var db = await CreateFixture(); var store = new SqlNotificationSubscriptionStore(db);
        var context = await store.GetContextAsync(default); Assert.NotNull(context); Assert.Equal(1, context.EmployeeId); Assert.False(context.HasSender);
        var own = new NotificationSubscription(socket.Endpoint, 11, 1); Assert.True(await store.EnsureAsync(own, true, default));
        Assert.False(await store.EnsureAsync(new(socket.Endpoint, 11, 2), true, default));
        Assert.False(await store.EnsureAsync(new(socket.Endpoint, 14, 139), true, default));
        await store.RemoveAsync(new(socket.Endpoint, 14, 125), default);
        Assert.Equal(11, Assert.Single(await db.QueryAsync<int>("Test.NotReplaced", """
            SELECT КодУсловия
            FROM dbo.РегистрацияРассылки
            WHERE IPАдрес = @Address
            AND Порт = @Port
            """, socket.Endpoint, default)));
        await store.RemoveAsync(own, default);
    }

    [SqlStandFact]
    public async Task NewOpeningReplacesStaleEndpointAndRecountsButRoutineRenewalDoesNot()
    {
        await using var socket = Socket(); await using var db = await CreateFixture(); var store = new SqlNotificationSubscriptionStore(db);
        var own = new NotificationSubscription(socket.Endpoint, 11, 1); Assert.True(await store.EnsureAsync(own, true, default));
        var doc = new NotificationSubscription(socket.Endpoint, 14, 125); int before = await Usage(db);
        Assert.True(await store.EnsureAsync(doc, true, default)); Assert.Equal(before + 1, await Usage(db));
        Assert.True(await store.EnsureAsync(doc, true, default)); Assert.Equal(before + 2, await Usage(db));
        Assert.True(await store.EnsureAsync(doc, false, default)); Assert.Equal(before + 2, await Usage(db));
    }

    private static UdpNotificationSource Socket() => new(new(IPAddress.Loopback, 0), IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
    private static async Task<Fixture> CreateFixture()
    {
        var db = await Fixture.CreateAsync();
        try
        {
            // Schema-only import has no condition dictionary data. Seed only this rollback transaction, never the live stand.
            await db.ExecuteAsync("""
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.РегистрацияРассылкиУсловия
                    WHERE КодУсловия = 11)
                INSERT dbo.РегистрацияРассылкиУсловия (КодУсловия, Описание) VALUES (11, 'DV-NOTIFY-employee');
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.РегистрацияРассылкиУсловия
                    WHERE КодУсловия = 14)
                INSERT dbo.РегистрацияРассылкиУсловия (КодУсловия, Описание) VALUES (14, 'DV-NOTIFY-document');
                """);
            return db;
        }
        catch { await db.DisposeAsync(); throw; }
    }
    private const string UsageSql = """
        SELECT ISNULL (SUM (N), 0)
        FROM dbo.ДокументыИспользование
        WHERE КодДокумента = 125
        AND КодСотрудника = 1
        """;
    private static async Task<int> Usage(Fixture db) => Assert.Single(await db.QueryAsync<int>("Test.Usage", UsageSql, null, default));
    private sealed class FailingWrite(ITransactionalDatabaseExecutor inner) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => inner.QueryAsync<T>(name, sql, parameters, token, type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => inner.WriteAsync<T>(name,
            """
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.РегистрацияРассылкиУсловия
                    WHERE КодУсловия = 14)
                INSERT dbo.РегистрацияРассылкиУсловия (КодУсловия, Описание) VALUES (14, 'DV-NOTIFY-rollback');
                
                """
            + sql + "\nRAISERROR('Synthetic registration failure',16,1);", parameters, token, type);
    }
}
