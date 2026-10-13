using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Guarded SQL stand tests: all synthetic messages, application grants and receipt changes roll back together.
/// Existing triggers stay enabled; fixture updates sender/time only to represent historical incoming messages.</summary>
[Collection("SQL stand")]
public sealed class MessageSqlStandTests
{
    internal static async Task<int> Message(Fixture db, string body, int sender = 2, int personal = 0, int document = 125)
    {
        return Assert.Single(await db.QueryAsync<int>("Test.MessageSeed", """
            INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Body, @Document,
                1, 'test');
            DECLARE @Id int = CONVERT (int, SCOPE_IDENTITY ());
            UPDATE dbo.Сообщения SET КодСотрудникаОтправителя = @Sender,
            Отправитель = 'Sender RU',
            Sender = 'Sender EN',
            Получатели = 'Recipients RU',
            Recipients = 'Recipients EN',
            Персональное = @Personal,
            Отправлено = '20260930 12:00:00'
            WHERE КодСообщения = @Id;
            SELECT @Id;
            """, new { Body = body, Document = document, Sender = sender, Personal = personal }, default));
    }
    internal static Task Receipt(Fixture db, int message, int employee, bool read = false, int? parent = null) => db.ExecuteAsync("""
        INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя, КодСообщенияОсновного, Прочитано) VALUES (@Message,
            @Employee, @Parent, CASE WHEN @Read = 1 THEN '20260930 13:00:00'
            ELSE NULL
            END);
        """, new { Message = message, Employee = employee, Read = read, Parent = parent });

    [SqlStandFact]
    public async Task OwnReceiptHasPriorityAndChildrenLanguagePagingAndNoReadWritesArePreserved()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0);
        var reader = new SqlMessageReader(db);
        int own = await Message(db, "DV-MSG-own", personal: 1); await Receipt(db, own, 1); await Receipt(db, own, 2, true);
        int other = await Message(db, "DV-MSG-sub", sender: 3); await Receipt(db, other, 2);
        int outgoing = await Message(db, "DV-MSG-outgoing", sender: 1); await Receipt(db, outgoing, 3);
        int child = await Message(db, "DV-MSG-child", sender: 3); await Receipt(db, child, 1, parent: own);
        var page = await reader.ReadAsync(new(1), 125, new(size: 2), default);
        Assert.Equal(new[] { child, outgoing }, page!.Items.Select(m => m.Id)); Assert.True(page.HasMore);
        Assert.False(page.Items[0].IsRead); Assert.True(page.Items[1].IsRead);
        var last = await reader.ReadAsync(new(1), 125, new(2, 2), default);
        Assert.Equal(new[] { other, own }, last!.Items.Select(m => m.Id)); Assert.False(last.HasMore);
        Assert.All(last.Items, m => Assert.False(m.IsRead));
        Assert.All(last.Items, m => Assert.Equal("Sender RU", m.Sender));
        Assert.Equal(4, Assert.Single(await db.QueryAsync<int>("Test.UnchangedReceipts", """
            SELECT COUNT (*)
            FROM dbo.ПолучателиСообщений
            WHERE Прочитано IS NULL
            """, null, default)));
        await db.ExecuteAsync("""
            IF NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Языки
                WHERE Язык = 'en')
            INSERT Инвентаризация.dbo.Языки (Язык, Описание) VALUES ('en', 'DV-MSG-English');
            UPDATE Инвентаризация.dbo.Сотрудники SET Язык = 'en'
            WHERE КодСотрудника = 1;
            """);
        page = await reader.ReadAsync(new(1), 125, new(), default);
        Assert.All(page!.Items, m => { Assert.Equal("Sender EN", m.Sender); Assert.Equal("Recipients EN", m.Recipients); });
        Assert.Empty((await reader.ReadAsync(new(1), 124, new(), default))!.Items);
        Assert.Empty((await reader.ReadAsync(new(1), 125, new(100), default))!.Items);
        Assert.Null(await reader.ReadAsync(new(1, 1), 125, new(), default));
        Assert.Null(await reader.ReadAsync(new(3), 140, new(), default));
    }

    [SqlStandFact]
    public async Task ObserverSeesOnlyNonPersonalMessagesAndSqlMinIgnoresUnreadNulls()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlMessageReader(db);
        int visible = await Message(db, "DV-MSG-observer", sender: 3); await Receipt(db, visible, 2); await Receipt(db, visible, 3, true);
        int hidden = await Message(db, "DV-MSG-personal", sender: 3, personal: 1); await Receipt(db, hidden, 2);
        Assert.Empty((await reader.ReadAsync(new(1), 125, new(), default))!.Items);
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (24, 'DV-MSG-observer');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (24, 1);
            """);
        var message = Assert.Single((await reader.ReadAsync(new(1), 125, new(), default))!.Items);
        Assert.Equal(visible, message.Id); Assert.True(message.IsRead);
        await db.GrantAsync(0);
        Assert.Contains((await reader.ReadAsync(new(1), 125, new(), default))!.Items, m => m.Id == hidden && !m.IsRead);
        int self = await Message(db, "DV-MSG-self", sender: 2); await Receipt(db, self, 2);
        Assert.True((await reader.ReadAsync(new(1), 125, new(), default))!.Items.Single(m => m.Id == self).IsRead);
    }

    [SqlStandFact]
    public async Task RevokedSubstitutionCannotReadCapturedDocumentMessages()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlMessageReader(db);
        Assert.Null(await reader.ReadAsync(new(2, 4), 139, new(), default));
        await db.GrantAsync(0); await db.SeedMessageAsync();
        Assert.Single((await reader.ReadAsync(new(2, 4), 139, new(), default))!.Items);
        await db.ResetGrantAsync(); Assert.Null(await reader.ReadAsync(new(2, 4), 139, new(), default));
    }

    [SqlStandFact]
    public async Task CountsAreDirectFolderMembershipsAndRefreshAfterEndWorkAndHonorRole23()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlArchiveReader(db);
        var workspace = await reader.GetWorkspaceAsync(default); WorkspaceRules.Validate(workspace);
        Assert.Equal(new[] { 125, 10, 3, 0 }, workspace.Counters.OrderBy(c => c.Key.FolderId ?? 0).Select(c => c.Total));
        int message = await Message(db, "DV-MSG-counter"); await Receipt(db, message, 1);
        // The work trigger derives unread from actual main-message receipts, overriding an arbitrary flag assignment.
        await db.ExecuteAsync("""
            UPDATE dbo.ДокументыВРаботе SET Прочитан = 0
            WHERE КодДокумента = 125
            AND КодСотрудника = 1
            """);
        workspace = await reader.GetWorkspaceAsync(default);
        var before = workspace.Counters.Single(c => c.Key == new WorkFolderKey(1));
        Assert.True(before.Unread > 0);
        Assert.NotNull(await new SqlWorkBatchStore(db).ApplyBatchAsync(new(1, [125], [], true), default));
        var after = (await reader.GetWorkspaceAsync(default)).Counters.Single(c => c.Key == new WorkFolderKey(1));
        Assert.Equal(before.Total - 1, after.Total); Assert.Equal(before.Unread - 1, after.Unread);
        await db.ExecuteAsync("""
            DELETE dbo.ПраваДокументы
            WHERE КодДокумента = 124
            AND КодСотрудника = 1
            """);
        Assert.Equal(123, (await reader.GetWorkspaceAsync(default)).Counters.Single(c => c.Key == new WorkFolderKey(1)).Total);
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (23, 'DV-MSG-all-work');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (23, 1);
            """);
        Assert.Equal(124, (await reader.GetWorkspaceAsync(default)).Counters.Single(c => c.Key == new WorkFolderKey(1)).Total);
    }
}
