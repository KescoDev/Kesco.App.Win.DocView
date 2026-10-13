using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>DIV-003 and original message/queue/delivery rules on synthetic SQL fixtures, with all changes rolled back.</summary>
[Collection("SQL stand")]
public sealed class MessageSendSqlStandTests
{
    [SqlStandFact]
    public async Task ProductionExecutorRollsBackPrepareButPreservesNonAtomicEffectsAfterError()
    {
        var db = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(db);
        string marker = "DV-SEND-" + Guid.NewGuid().ToString("N"); MessageQueuedReceipt? receipt = null;
        try
        {
            var failing = new SqlMessageSendStore(new AfterWrite(db), new NoDispatch());
            await Assert.ThrowsAsync<MessageSendException>(() => failing.PrepareAsync(new(125, marker, [2, 3], false), default));
            Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.PrepareRollback", """
                SELECT COUNT (*)
                FROM dbo.Сообщения
                WHERE Сообщение = @Marker
                """, new { Marker = marker }, default)));
            receipt = (await new SqlMessageSendStore(db, new NoDispatch()).PrepareAsync(new(125, marker, [2], false), default))!;
            var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => db.ExecuteNonAtomicAsync<int>("Test.NonAtomicFailure",
                """
                    UPDATE dbo.Сообщения SET Сообщение = @Body
                    WHERE КодСообщения = @MessageId;
                    RAISERROR ('Synthetic dispatch failure', 16, 1);
                    """,
                new { receipt.MessageId, Body = marker + "-changed" }, default));
            Assert.True(error.CommitOutcomeUnknown);
            Assert.Equal(marker + "-changed", Assert.Single(await db.QueryAsync<string>("Test.NonAtomicPersisted", """
                SELECT Сообщение
                FROM dbo.Сообщения
                WHERE КодСообщения = @MessageId
                """, receipt, default)));
        }
        finally
        {
            await FolderCreateSqlStandTests.Guard(db);
            await db.WriteAsync<int>("Test.SendCleanup", """
                DELETE dbo.ПолучателиСообщенийНаОтправку
                WHERE КодСообщения IN (
                    SELECT КодСообщения
                    FROM dbo.Сообщения
                    WHERE Сообщение LIKE @Prefix);
                DELETE dbo.Сообщения
                WHERE Сообщение LIKE @Prefix;
                SELECT 1;
                """, new { Prefix = marker + "%" }, default);
        }
    }
    [SqlStandFact]
    public async Task AnyMissingRecipientRejectsWholeMessageBeforeInsertAndHiddenDocumentCannotSend()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlMessageSendStore(db, new NoDispatch());
        var baseline = await SqlFixtureSnapshot.ReadAsync(db);
        Assert.Null(await store.PrepareAsync(new(125, "DV-SEND-missing", [2, int.MaxValue], false), default));
        Assert.Null(await store.PrepareAsync(new(139, "DV-SEND-hidden", [2], false), default));
        Assert.Equal(baseline, await SqlFixtureSnapshot.ReadAsync(db));
        Assert.NotNull(await store.LoadAsync([125, 126], default)); Assert.Null(await store.LoadAsync([125, 139], default));
        await db.ExecuteAsync("""
            DELETE dbo.Настройки
            WHERE SID = SUSER_SID ();
            """);
        var absent = await SqlFixtureSnapshot.ReadAsync(db);
        Assert.True((await store.LoadAsync([125], default))!.GoToNext);
        Assert.Equal(absent, await SqlFixtureSnapshot.ReadAsync(db));
        await db.ExecuteAsync("""
            INSERT dbo.Настройки (КодЛица, ПереходНаСледующийПриОтправкеСообщения)
            SELECT КодЛицаЗаказчика,
            0
            FROM Инвентаризация.dbo.Сотрудники
            WHERE КодСотрудника = 1;
            """);
        var explicitSetting = await SqlFixtureSnapshot.ReadAsync(db);
        Assert.False((await store.LoadAsync([125], default))!.GoToNext);
        Assert.Equal(explicitSetting, await SqlFixtureSnapshot.ReadAsync(db));
    }
    [SqlStandFact]
    public async Task AllRecipientsIncludingExistingInactiveAreQueuedAndTriggerUsesRealOperator()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlMessageSendStore(db, new NoDispatch());
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET Состояние = 3
            WHERE КодСотрудника = 3;
            """);
        var receipt = (await store.PrepareAsync(new(125, "DV-SEND-all", [2, 3], false), default))!;
        Assert.Equal(125, receipt.DocumentId);
        Assert.Equal(new[] { 2, 3 }, await db.QueryAsync<int>("Test.Recipients", """
            SELECT КодСотрудникаПолучателя
            FROM dbo.ПолучателиСообщенийНаОтправку
            WHERE КодСообщения = @MessageId
            ORDER BY КодСотрудникаПолучателя
            """, receipt, default));
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.Sender", """
            SELECT КодСотрудникаОтправителя
            FROM dbo.Сообщения
            WHERE КодСообщения = @MessageId
            """, receipt, default)));
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.NotDispatched", """
            SELECT COUNT (*)
            FROM dbo.ПолучателиСообщений
            """, null, default)));
    }
    [SqlStandFact]
    public async Task ExplicitStandEmulatorDeliversThroughOriginalProcedureAndRetainsPersonalFlag()
    {
        await using var db = await Fixture.CreateAsync(); var adapter = new RollbackNonAtomic(db); var dispatch = new SqlStandMessageDispatcher(adapter);
        var store = new SqlMessageSendStore(db, dispatch);
        var receipt = (await store.PrepareAsync(new(125, "DV-SEND-personal", [2], true), default))!;
        Assert.True(await store.DispatchAsync(receipt, default));
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.QueueDrained", """
            SELECT COUNT (*)
            FROM dbo.ПолучателиСообщенийНаОтправку
            """, null, default)));
        Assert.Equal(2, Assert.Single(await db.QueryAsync<int>("Test.Delivered", """
            SELECT КодСотрудникаПолучателя
            FROM dbo.ПолучателиСообщений
            WHERE КодСообщения = @MessageId
            AND КодСообщенияОсновного IS NULL
            """, receipt, default)));
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.Personal", """
            SELECT CONVERT (int, Персональное)
            FROM dbo.Сообщения
            WHERE КодСообщения = @MessageId
            """, receipt, default)));
        Assert.True(Assert.Single(await db.QueryAsync<int>("Test.Work", """
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе
            WHERE КодДокумента = 125
            AND КодСотрудника = 2
            """, null, default)) > 0);
    }
    [SqlStandFact]
    public async Task SendAndRemoveWaitsForRealStandDeliveryAndMissingRecipientLeavesWorkUntouched()
    {
        await using var db = await Fixture.CreateAsync(); var dispatch = new SqlStandMessageDispatcher(new RollbackNonAtomic(db));
        var store = new SqlMessageSendStore(db, dispatch); var work = new WorkBatchService(new SqlWorkBatchStore(db), NullLogger<WorkBatchService>.Instance);
        var service = new MessageSendService(store, work, NullLogger<MessageSendService>.Instance);
        var refused = await service.SendAsync(new(1), [125], "DV-SEND-refused", [new(2, true), new(int.MaxValue, true)], true, default);
        Assert.Equal(MessageSendStatus.Unavailable, refused.Status); Assert.Empty(refused.Prepared);
        Assert.Single((await work.ReadAsync(1, [125], default))!.Documents[0].Placements);
        var sent = await service.SendAsync(new(1), [125], "DV-SEND-complete", [new(2, true)], true, default);
        Assert.Equal(MessageSendStatus.Completed, sent.Status); Assert.Equal(1, sent.Dispatched); Assert.Equal(1, sent.WorkRemoval!.Removed);
        Assert.Empty((await work.ReadAsync(1, [125], default))!.Documents[0].Placements);
        Assert.Equal(2, Assert.Single(await db.QueryAsync<int>("Test.FinalRecipient", """
            SELECT КодСотрудникаПолучателя
            FROM dbo.ПолучателиСообщений
            WHERE КодСообщения = @MessageId
            AND КодСообщенияОсновного IS NULL
            """, sent.Prepared[0], default)));
    }
    private sealed class NoDispatch : IMessageDispatcher
    { public Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token) => throw new InvalidOperationException("Dispatch was not requested."); }
    private sealed class AfterWrite(ITransactionalDatabaseExecutor inner) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string n, string s, object? p, CancellationToken t, CommandType c = CommandType.Text) => inner.QueryAsync<T>(n, s, p, t, c);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string n, string s, object? p, CancellationToken t, CommandType c = CommandType.Text) => inner.WriteAsync<T>(n, s + "\nRAISERROR('Synthetic prepare failure',16,1);", p, t, c);
    }
    /// <summary>Test-only adapter runs the real dispatch SQL inside the fixture's rollback transaction; production autocommit is tested separately.</summary>
    private sealed class RollbackNonAtomic(ITransactionalDatabaseExecutor inner) : INonTransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string n, string s, object? p, CancellationToken t, CommandType c = CommandType.Text) => inner.QueryAsync<T>(n, s, p, t, c);
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string n, string s, object? p, CancellationToken t, CommandType c = CommandType.Text) => inner.WriteAsync<T>(n, s, p, t, c);
    }
}
