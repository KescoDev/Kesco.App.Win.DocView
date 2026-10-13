using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;
using static DocView.Tests.MessageSqlStandTests;

namespace DocView.Tests;

/// <summary>Real legacy marking procedures on guarded, rollback-only synthetic data; no schema or notification registration changes.</summary>
[Collection("SQL stand")]
public sealed class MessageReadSqlStandTests
{
    [SqlStandFact]
    public async Task MainRangeReadAndMaxOnlyUnreadPreserveChildrenOtherDocumentsAndLegacyRedo()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlMessageReadStore(db);
        int first = await Message(db, "DV-READ-first"); await Receipt(db, first, 1);
        int middle = await Message(db, "DV-READ-middle"); await Receipt(db, middle, 1, true);
        int other = await Message(db, "DV-READ-other", document: 124); await Receipt(db, other, 1);
        int child = await Message(db, "DV-READ-child"); await Receipt(db, child, 1, parent: first);
        int last = await Message(db, "DV-READ-last"); await Receipt(db, last, 1); await Receipt(db, last, 2);
        var read = await store.MarkAsync(1, 125, true, default);
        Assert.Equal(new(1, 125, first, last, true), read);
        var rows = await ReadRows(db); Assert.All(rows.Where(r => r.Id == first || r.Id == middle || r.Id == last && r.Employee == 1), r => Assert.True(r.IsRead));
        Assert.All(rows.Where(r => r.Id == other || r.Id == child || r.Employee == 2), r => Assert.False(r.IsRead));
        Assert.Null(await store.MarkAsync(1, 125, true, default));
        var unread = await store.MarkAsync(1, 125, false, default); Assert.Equal(new(1, 125, first, last, false), unread);
        rows = await ReadRows(db); Assert.True(rows.Single(r => r.Id == first).IsRead); Assert.False(rows.Single(r => r.Id == last && r.Employee == 1).IsRead);
        Assert.True(await store.ReplayAsync(unread!, true, default));
        Assert.True(await store.ReplayAsync(unread!, false, default));
        rows = await ReadRows(db); Assert.All(rows.Where(r => r.Employee == 1 && r.Id != other && r.Id != child), r => Assert.False(r.IsRead));
        Assert.False(await store.ReplayAsync(unread! with { DocumentId = 124 }, true, default));
        Assert.Null(await store.MarkAsync(3, 125, true, default)); Assert.Null(await store.MarkAsync(1, 140, true, default));
    }

    [SqlStandFact]
    public async Task SelectionMarksAllCurrentEmployeesAndReplayRechecksRevokedGrant()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0);
        int id = await Message(db, "DV-READ-context"); await Receipt(db, id, 1); await Receipt(db, id, 2); await Receipt(db, id, 3);
        var store = new SqlMessageReadStore(db); var service = new MessageReadService(store, NullLogger<MessageReadService>.Instance);
        var history = new WorkHistory(new(new SqlWorkBatchStore(db), NullLogger<WorkBatchService>.Instance), messages: service);
        var receipts = new List<MessageReadReceipt>();
        await foreach (var receipt in service.MarkSelectionAsync([125], true, default)) { receipts.Add(receipt); history.RecordRead(receipt); }
        Assert.Equal(new[] { 1, 2 }, receipts.Select(r => r.EmployeeId));
        Assert.Equal(new[] { true, true, false }, (await ReadRows(db)).Select(r => r.IsRead));
        Assert.Equal(2, await history.ReplayAsync(false, 2, default)); Assert.All(await ReadRows(db), r => Assert.False(r.IsRead));
        Assert.Equal(2, await history.ReplayAsync(true, 2, default));
        await db.ResetGrantAsync();
        Assert.Null(await store.MarkAsync(2, 125, true, default)); Assert.False(await store.ReplayAsync(receipts[1], false, default));
    }

    [SqlStandFact]
    public async Task OptionsReadUsesLegacyDefaultAndDoesNotCreateSettingsOrActivity()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlMessageReadStore(db);
        var baseline = await SqlFixtureSnapshot.ReadAsync(db);
        var current = await db.QueryAsync<int?>("Test.CurrentReadSetting", """
            SELECT ВремяОтметкиПрочтения
            FROM dbo.vwНастройки
            """, null, default);
        Assert.Equal(new MessageReadOptions(current.Count == 0 ? 5000 : current[0] ?? 5000), await store.GetOptionsAsync(default));
        Assert.Equal(baseline, await SqlFixtureSnapshot.ReadAsync(db));
        // Only this fixture transaction sees the absent/default branch; disposal restores the original complete row.
        await db.ExecuteAsync("""
            DELETE dbo.Настройки
            WHERE SID = SUSER_SID ();
            """);
        var absent = await SqlFixtureSnapshot.ReadAsync(db);
        Assert.Equal(new MessageReadOptions(5000), await store.GetOptionsAsync(default));
        Assert.Equal(absent, await SqlFixtureSnapshot.ReadAsync(db));
        await db.ExecuteAsync("""
            INSERT dbo.Настройки (КодЛица, ВремяОтметкиПрочтения)
            SELECT КодЛицаЗаказчика,
            777
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """);
        var explicitSetting = await SqlFixtureSnapshot.ReadAsync(db);
        Assert.Equal(new MessageReadOptions(777), await store.GetOptionsAsync(default));
        Assert.Equal(explicitSetting, await SqlFixtureSnapshot.ReadAsync(db));
    }

    private static Task<IReadOnlyList<Row>> ReadRows(Fixture db) => db.QueryAsync<Row>("Test.ReadMarks", """
        SELECT p.КодСообщения AS Id,
        p.КодСотрудникаПолучателя AS Employee,
        CONVERT (bit, CASE WHEN p.Прочитано IS NULL THEN 0
            ELSE 1
            END) AS IsRead
        FROM dbo.ПолучателиСообщений p
        JOIN dbo.Сообщения m ON p.КодСообщения = m.КодСообщения
        WHERE m.Сообщение LIKE N'DV-READ-%'
        ORDER BY p.КодСообщения,
        p.КодСотрудникаПолучателя;
        """, null, default);
    private sealed record Row(int Id, int Employee, bool IsRead);
}
