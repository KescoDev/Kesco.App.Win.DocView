using System.Data;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B05 rules against original SQL2022 views/triggers; all fixture DML rolls back, with no schema/trigger changes.</summary>
[Collection("SQL stand")]
public sealed class FolderRuleSqlStandTests
{
    private static async Task<WorkFolderKey> Folder(Fixture db)
        => (await new SqlFolderWriter(db).CreateAsync(new(1), "DV-RULE-" + Guid.NewGuid().ToString("N"), default))!.Key;
    private static async Task<FolderRuleSnapshot> Rule(SqlFolderRuleStore store, WorkFolderKey folder, FolderRuleDefinition definition)
    {
        var result = await store.SaveAsync(folder, definition, null, default);
        Assert.Equal(FolderRuleOutcome.Completed, result.Outcome); return Assert.IsType<FolderRuleSnapshot>(result.Rule);
    }
    private static Task SeedMessage(Fixture db, int doc, string body, int sender = 1) => db.ExecuteAsync("""
        INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Body, @Doc, 1, 'test');
        DECLARE @Message int = CONVERT (int, SCOPE_IDENTITY ());
        UPDATE dbo.Сообщения SET КодСотрудникаОтправителя = @Sender
        WHERE КодСообщения = @Message;
        INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя) VALUES (@Message, 1),
        (@Message, 2);
        """, new { Doc = doc, Body = body, Sender = sender });

    [SqlStandFact]
    public async Task CrudReceiptsPreserveRawTextRejectEncodingAndCompareCompleteRevisions()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        Assert.Empty((await store.ReadAsync(folder, new(), default))!.Items);
        var definition = new FolderRuleDefinition("Имя", SenderId: 2, MessageText: "[%]_\t\r\n\u00a0", NotPersonId: 1);
        var original = await Rule(store, folder, definition); Assert.Equal(definition, original.Definition); Assert.Equal(1, original.ModifiedBy);
        Assert.Equal(original, (await store.ReadAsync(folder, new(), default))!.Items.Single());
        var unchanged = await store.SaveAsync(folder, definition, original, default);
        Assert.Equal(FolderRuleOutcome.Unchanged, unchanged.Outcome); Assert.Equal(original, unchanged.Rule);
        Assert.Equal(FolderRuleOutcome.DuplicateName, (await store.SaveAsync(folder, definition with { Name = "имя", SenderId = 1 }, null, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.DuplicateConditions, (await store.SaveAsync(folder, definition with { Name = "Other" }, null, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.InvalidEncoding, (await store.SaveAsync(folder, definition with { Name = "Emoji", MessageText = "😀" }, null, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.InvalidReference, (await store.SaveAsync(folder, definition with { Name = "hidden", RelatedDocumentId = 140 }, null, default)).Outcome);
        var renamed = await store.SaveAsync(folder, definition with { Name = "Другой" }, original, default); Assert.Equal(FolderRuleOutcome.Completed, renamed.Outcome);
        Assert.Equal(FolderRuleOutcome.Stale, (await store.SaveAsync(folder, definition, original, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.Stale, (await store.DeleteRulesAsync([original], default)).Outcome);
        Assert.Equal(FolderRuleOutcome.Completed, (await store.DeleteRulesAsync([renamed.Rule!], default)).Outcome);
        Assert.Empty((await store.ReadAsync(folder, new(), default))!.Items);
        Assert.Null(await store.ReadAsync(new(2, folder.FolderId), new(), default));
    }

    [SqlStandFact]
    public async Task OriginalManualApplyUsesLiteralTextAndDoesNotInventUndoTransitions()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        await SeedMessage(db, 123, "DV-RULE literal [%]_ marker"); await SeedMessage(db, 124, "DV-RULE literal xyz marker");
        var rule = await Rule(store, folder, new("literal", MessageText: "literal [%]_"));
        var request = new FolderRuleApplyRequest(rule, new(1), false);
        var preview = await store.PreviewAsync(request, default); Assert.Equal(1, preview.Matched); Assert.Equal(new[] { 123 }, preview.Sample);
        Assert.Empty((await new SqlArchiveReader(db).GetDocumentsAsync(folder, new(), default)).Items);
        Assert.True(preview.UsesAuthorizedViewScope);
        var applied = await store.ApplyAsync(request, default); Assert.Equal(FolderRuleOutcome.AppliedWithoutTransitionReceipt, applied.Outcome); Assert.Null(applied.Receipt);
        Assert.Equal(123, Assert.Single((await new SqlArchiveReader(db).GetDocumentsAsync(folder, new(), default)).Items).DocumentId);
        Assert.DoesNotContain((await new SqlArchiveReader(db).GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 123);
        Assert.Equal(FolderRuleOutcome.AppliedWithoutTransitionReceipt, (await store.ApplyAsync(request, default)).Outcome);
        Assert.Equal(0, (await store.PreviewAsync(request, default)).WouldRemoveRoot);
        Assert.Equal(FolderRuleOutcome.Completed, (await store.PreviewAsync(new(rule, folder, false), default)).Outcome);
        Assert.Equal(0, (await store.PreviewAsync(new(rule, folder, false), default)).Matched);
    }

    [SqlStandFact]
    public async Task NativePreviewPreservesOriginalNegativeLinkDefectAndIndependentMessages()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        await SeedMessage(db, 123, "DV-RULE directional", 2); await SeedMessage(db, 124, "DV-RULE directional", 2);
        await SeedMessage(db, 125, "DV-RULE directional", 2); await SeedMessage(db, 122, "DV-RULE other", 2);
        await SeedMessage(db, 122, "DV-RULE directional", 3);
        await db.ExecuteAsync("""
            INSERT dbo.СвязиДокументов (КодДокументаОснования, КодДокументаВытекающего, ПорядокОснования, ПорядокВытекающего,
                Изменил, Изменено) VALUES (123, 124, 0, 0, 1, GETUTCDATE ()),
            (124, 125, 0, 0, 1, GETUTCDATE ()),
            (125, 123, 0, 0, 1, GETUTCDATE ());
            """);
        var rule = await Rule(store, folder, new("negative", SenderId: 2, MessageText: "DV-RULE directional", UnrelatedDocumentId: 123));
        var preview = await store.PreviewAsync(new(rule, new(1), false), default);
        Assert.Empty(preview.Sample!); Assert.Equal(0, preview.Matched);
        Assert.Equal(FolderRuleOutcome.AppliedWithoutTransitionReceipt, (await store.ApplyAsync(new(rule, new(1), false), default)).Outcome);
        Assert.Empty((await new SqlArchiveReader(db).GetDocumentsAsync(folder, new(), default)).Items);
        var positive = await Rule(store, folder, new("positive", MessageText: "DV-RULE directional", RelatedDocumentId: 123));
        Assert.Equal(new[] { 123, 124, 125 }, (await store.PreviewAsync(new(positive, new(1), false), default)).Sample);
    }

    [SqlStandFact]
    public async Task OriginalServerRootScopeIncludesVisibleWorkspacesAndRevocationBlocksNewCalls()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0);
        await SeedMessage(db, 123, "DV-RULE-substitution");
        await db.ExecuteAsync("""
            INSERT dbo.vwДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов) VALUES (123, 2, NULL);
            """);
        var folder = (await new SqlArchiveReader(db).GetWorkspaceAsync(default)).Folders.First(x => x.Key.EmployeeId == 2).Key;
        var store = new SqlFolderRuleStore(db);
        var rule = await Rule(store, folder, new("substitution", MessageText: "DV-RULE-substitution"));
        var result = await store.ApplyAsync(new(rule, new(2), false), default);
        Assert.Equal(FolderRuleOutcome.AppliedWithoutTransitionReceipt, result.Outcome); Assert.Null(result.Receipt);
        var destination = (await new SqlArchiveReader(db).GetDocumentsAsync(folder, new(), default)).Items;
        Assert.Contains(destination, x => x.DocumentId == 123); Assert.Contains(destination, x => x.DocumentId == 139);
        Assert.DoesNotContain((await new SqlArchiveReader(db).GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 123);
        Assert.DoesNotContain((await new SqlArchiveReader(db).GetDocumentsAsync(new(2), new(0, 200), default)).Items, x => x.DocumentId == 123);
        // Existing triggers prohibit retroactive changes to an active assignment. Roll back the
        // synthetic grant to its saved baseline, rather than disabling those production safeguards.
        await db.ResetGrantAsync();
        Assert.Null(await store.ReadAsync(folder, new(), default));
        Assert.Equal(FolderRuleOutcome.Unavailable, (await store.ApplyAsync(new(rule, new(2), false), default)).Outcome);
    }

    [SqlStandFact]
    public async Task MissingOriginalRpcBoundaryRejectsBeforeAnyMembershipMutation()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db);
        await SeedMessage(db, 123, "DV-RULE-rollback");
        var rule = await Rule(new(db), folder, new("rollback", MessageText: "DV-RULE-rollback"));
        var fault = new FaultExecutor(db); var store = new SqlFolderRuleStore(fault);
        await Assert.ThrowsAnyAsync<Exception>(() => store.ApplyAsync(new(rule, new(1), false), default));
        var reader = new SqlArchiveReader(db);
        Assert.Empty((await reader.GetDocumentsAsync(folder, new(), default)).Items);
        Assert.Contains((await reader.GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 123);
    }

    [SqlStandFact]
    public async Task ScopeUsesHierarchyAndIdentitiesInsteadOfEqualFolderCaptions()
    {
        await using var db = await Fixture.CreateAsync(); var writer = new SqlFolderWriter(db);
        var destination = (await writer.CreateAsync(new(1), "DV-identical-caption", default))!;
        var source = (await writer.CreateAsync(new(1), "DV-identical-caption", default))!;
        var child = (await writer.CreateAsync(source.Key, "DV-child", default))!;
        await SeedMessage(db, 123, "DV-RULE-subtree");
        await new SqlWorkBatchStore(db).ReplayBatchAsync([new(123, child.Key, true)], default);
        var store = new SqlFolderRuleStore(db); var rule = await Rule(store, destination.Key, new("subtree", MessageText: "DV-RULE-subtree"));
        Assert.Equal(0, (await store.PreviewAsync(new(rule, source.Key, false), default)).Matched);
        Assert.Equal(1, (await store.PreviewAsync(new(rule, source.Key, true), default)).Matched);
        var result = await store.ApplyAsync(new(rule, source.Key, true), default);
        Assert.Equal(FolderRuleOutcome.AppliedWithoutTransitionReceipt, result.Outcome); Assert.Null(result.Receipt);
        Assert.Equal(123, Assert.Single((await new SqlArchiveReader(db).GetDocumentsAsync(destination.Key, new(), default)).Items).DocumentId);
        Assert.Contains((await new SqlArchiveReader(db).GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 123);
        Assert.Single((await new SqlArchiveReader(db).GetDocumentsAsync(child.Key, new(), default)).Items);
    }

    [SqlStandFact]
    public async Task TypeExpansionAndEffectiveSignersExcludeRestrictionsAndRespectNegativePersons()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0); var folder = await Folder(db);
        foreach (int doc in new[] { 123, 124, 125 }) await SeedMessage(db, doc, "DV-RULE-facts");
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента IN (2, 3);
            UPDATE dbo.ТипыДокументов SET ТипДокумента = NULL
            WHERE КодТипаДокумента = 1;
            UPDATE dbo.Документы SET КодТипаДокумента = CASE КодДокумента WHEN 123 THEN 2 WHEN 124 THEN 3
            ELSE 1
            END
            WHERE КодДокумента IN (123, 124, 125);
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 1, 0),
            (124, 2, 0);
            -- Document 125 already has lasting B11 persons 1/2; this rule fixture retains only person 2.
            DELETE dbo.ЛицаДокументов
            WHERE КодДокумента = 125
            AND КодЛица = 1;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи)
            SELECT 123,
            КодИзображенияДокументаОсновного,
            2,
            0
            FROM dbo.Документы
            WHERE КодДокумента = 123;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи, Page, X, Y, Zoom)
            SELECT 124,
            КодИзображенияДокументаОсновного,
            1,
            101,
            1,
            0,
            0,
            100
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            """);
        var store = new SqlFolderRuleStore(db);
        var positive = await Rule(store, folder, new("positive-facts", FolderRuleMode.Sent, SignerId: 2, TypeId: 2,
            TypeExpansion: FolderRuleTypeExpansion.Synonyms, PersonId: 1, MessageText: "DV-RULE-facts"));
        Assert.Equal(new[] { 123 }, (await store.PreviewAsync(new(positive, new(1), false), default)).Sample);
        var negative = await Rule(store, folder, new("negative-facts", TypeId: 2, TypeExpansion: FolderRuleTypeExpansion.Synonyms,
            NotSignerId: 1, NotPersonId: 1, MessageText: "DV-RULE-facts"));
        Assert.Equal(new[] { 124 }, (await store.PreviewAsync(new(negative, new(1), false), default)).Sample);
        var descendants = await Rule(store, folder, new("descendants", TypeId: 1, TypeExpansion: FolderRuleTypeExpansion.Descendants, MessageText: "DV-RULE-facts"));
        Assert.Equal(new[] { 123, 124, 125 }, (await store.PreviewAsync(new(descendants, new(1), false), default)).Sample);
    }

    [SqlStandFact]
    public async Task CompleteSelectionRevisionCheckPreventsPartialDelete()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        var first = await Rule(store, folder, new("first", MessageText: "one"));
        var second = await Rule(store, folder, new("second", MessageText: "two"));
        var current = (await store.SaveAsync(folder, second.Definition with { Name = "updated" }, second, default)).Rule!;
        Assert.Equal(FolderRuleOutcome.Stale, (await store.DeleteRulesAsync([first, second], default)).Outcome);
        Assert.Equal(2, (await store.ReadAsync(folder, new(), default))!.Items.Count);
        Assert.Equal(2, (await store.DeleteRulesAsync([first, current], default)).Deleted);
    }

    /// <summary>Rollback-only stand transaction wrapper injects a SQL failure between the two membership statements.</summary>
    private sealed class FaultExecutor(Fixture fixture) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text) => fixture.QueryAsync<T>(name, sql, args, token, type);
        public async Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text)
        {
            await fixture.ExecuteAsync("SAVE TRANSACTION RuleWrite;");
            try { return await fixture.QueryAsync<T>(name, sql.Replace("""
                IF @SourceId IS NULL
                    DELETE w
                """, "RAISERROR('Injected rule failure',16,1); RETURN; IF @SourceId IS NULL DELETE w"), args, token, type); }
            catch { await fixture.ExecuteAsync("ROLLBACK TRANSACTION RuleWrite;"); throw; }
        }
    }
}
