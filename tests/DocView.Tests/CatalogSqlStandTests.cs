using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original SQL views/triggers on the dedicated stand; every fixture mutation rolls back.</summary>
[Collection("SQL stand")]
public sealed class CatalogSqlStandTests
{
    [SqlStandFact]
    public async Task Initial_load_preserves_original_defaults_activity_and_reload_does_not_write_then_CAS_preserves_unrelated_fields()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db);
        await db.ExecuteAsync("""
            DELETE dbo.Настройки
            WHERE SID = SUSER_SID ();
            DELETE dbo.ПоследняяАктивностьСотрудника
            WHERE КодСотрудника = 1;
            """);
        var initial = (await store.ReadSessionAsync(default))!;
        Assert.NotNull(initial.Preferences); Assert.Equal(CatalogGrouping.PersonType, initial.Preferences.Grouping);
        Assert.False(initial.Preferences.IncludeSublevels); Assert.Equal(0, initial.Preferences.DocumentDateFilter);
        Assert.Equal(0, initial.Preferences.ArchiveDateFilter);
        Assert.Equal(Assert.Single(await db.QueryAsync<int?>("Test.EmployerOrganization", """
            SELECT КодЛицаЗаказчика
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, default)), initial.Preferences.CurrentOrganizationId);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.SettingsActivity", """
            SELECT COUNT (*)
            FROM dbo.ПоследняяАктивностьСотрудника
            WHERE КодСотрудника = 1;
            """, null, default)));
        await db.ExecuteAsync("""
            UPDATE dbo.ПоследняяАктивностьСотрудника SET Когда = '20000101'
            WHERE КодСотрудника = 1;
            """);
        Assert.NotNull((await store.ReadSessionAsync(default))!.Preferences);
        Assert.Equal(new DateTime(2000, 1, 1), Assert.Single(await db.QueryAsync<DateTime>("Test.NoReloadActivity", """
            SELECT Когда
            FROM dbo.ПоследняяАктивностьСотрудника
            WHERE КодСотрудника = 1;
            """, null, default)));
        Assert.Empty((await store.ReadPinnedAsync(default))!.DocumentIds);
        await GrantAllOrganizationRole(db);
        var prefs = new CatalogPreferences(null, CatalogGrouping.None);
        Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(prefs, null, default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE dbo.Настройки SET ВремяОтметкиПрочтения = 777,
            КодыДокументовСвязующих = '123,999'
            WHERE SID = SUSER_SID ();
            """);
        var changed = new CatalogPreferences(null, CatalogGrouping.Type, true);
        Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(changed, prefs, default)).Outcome);
        Assert.Equal(CatalogWriteOutcome.ContextChanged, (await store.SavePreferencesAsync(prefs, prefs, default)).Outcome);
        Assert.Equal(777, Assert.Single(await db.QueryAsync<int>("Test.UnrelatedSettings", """
            SELECT ВремяОтметкиПрочтения
            FROM dbo.Настройки
            WHERE SID = SUSER_SID ();
            """, null, default)));
        Assert.Equal("123,999", (await store.ReadPinnedAsync(default))!.Original);
        Assert.Equal(changed, (await store.ReadSessionAsync(default))!.Preferences);
    }

    [SqlStandFact]
    public async Task Authorized_pages_metadata_resolution_and_lookups_execute_against_original_views()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); var prefs = await Initialize(db, store);
        await db.ExecuteAsync("""
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 1, 0),
            (123, 2, 0);
            """);
        var first = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(), default);
        var second = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(100), default);
        Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore); Assert.DoesNotContain(second.Items, x => x.DocumentId is 139 or 140);
        Assert.NotNull(await store.ReadDetailsAsync(123, CatalogPath.Root, prefs, default)); Assert.Null(await store.ReadDetailsAsync(139, CatalogPath.Root, prefs, default));
        Assert.Equal(CatalogPath.Root, (await store.ResolveAsync(123, CatalogPath.Root, prefs, default)).Path);
        Assert.Null((await store.ResolveAsync(139, CatalogPath.Root, prefs, default)).Path);
        foreach (var kind in Enum.GetValues<LookupKind>().Where(kind => kind != LookupKind.Accounting))
        { var page = await store.ReadLookupAsync(kind, "", new(), default); Assert.InRange(page.Items.Count, 0, 100); Assert.Equal(page.Items.Count, page.Items.Select(x => x.Id).Distinct().Count()); }
        await Assert.ThrowsAsync<NotSupportedException>(() => store.ReadLookupAsync(LookupKind.Accounting, "", new(), default));
        var people = await store.ReadDocumentPeopleAsync(new CatalogDocumentContext(CatalogPath.Root, prefs), 123, new(), default);
        Assert.Equal(new[] { 1, 2 }, people.Items.Select(x => x.Id).Order());
        Assert.Empty((await store.ReadDocumentPeopleAsync(new CatalogDocumentContext(CatalogPath.Root, prefs), 139, new(), default)).Items);
    }

    [SqlStandFact]
    public async Task Pin_CAS_keeps_unavailable_ids_and_rejects_inaccessible_additions()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); await Initialize(db, store);
        await db.ExecuteAsync("""
            UPDATE dbo.Настройки SET КодыДокументовСвязующих = ' +123,999 '
            WHERE SID = SUSER_SID ();
            """);
        var pins = (await store.ReadPinnedAsync(default))!; Assert.Equal(123, Assert.Single(await store.ReadPinnedRowsAsync(pins, default)).DocumentId);
        Assert.Equal(CatalogWriteOutcome.PathMissing, (await store.SavePinnedAsync(pins.With(139, true), pins, default)).Outcome);
        Assert.Equal(" +123,999 ", (await store.ReadPinnedAsync(default))!.Original);
        Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePinnedAsync(pins.With(124, true), pins, default)).Outcome);
        Assert.Equal(CatalogWriteOutcome.ContextChanged, (await store.SavePinnedAsync(pins.With(125, true), pins, default)).Outcome);
        Assert.Equal("123,999,124", (await store.ReadPinnedAsync(default))!.Original);
    }

    [SqlStandFact]
    public async Task Direct_links_are_authorized_paged_and_map_raw_leaf_metadata()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); var prefs = await Initialize(db, store);
        await db.ExecuteAsync("""
            INSERT dbo.СвязиДокументов (КодДокументаОснования, КодДокументаВытекающего, ПорядокОснования, ПорядокВытекающего,
                Изменил, Изменено) VALUES (123, 124, 0, 0, 1, GETUTCDATE ()),
            (124, 125, 0, 0, 1, GETUTCDATE ()),
            (125, 123, 0, 0, 1, GETUTCDATE ());
            """);
        var context = new CatalogDocumentContext(CatalogPath.Root, prefs);
        Assert.True(await store.HasDirectLinksAsync(context, 123, default)); Assert.False(await store.HasDirectLinksAsync(context, 139, default));
        var page = await store.ReadLinkTreeAsync(context, 123, CatalogLinkDirection.Results, null, new(), new(), default);
        var leaf = Assert.Single(page.Items); Assert.Equal(124, leaf.DocumentId); Assert.Equal(124, leaf.Document!.DocumentId); Assert.False(leaf.HasChildren);
        Assert.Empty((await store.ReadLinkTreeAsync(context, 139, CatalogLinkDirection.Bases, null, new(), new(), default)).Items);
        var groups = await store.ReadLinkTreeAsync(context, 123, CatalogLinkDirection.Results, null, new(1), new(), default);
        var group = Assert.Single(groups.Items); Assert.Equal(DocumentLinkNodeKind.Type, group.Key.Kind); Assert.Null(group.Document);
        Assert.Equal(124, Assert.Single((await store.ReadLinkTreeAsync(context, 123, CatalogLinkDirection.Results, group.Key, new(1), new(), default)).Items).DocumentId);
        Assert.Equal(new[] { 124, 125 }, (await store.ReadLinkedAsync(123, CatalogLinkDirection.Both, new(), default)).Items.Select(x => x.DocumentId));
        Assert.NotNull(await store.ReadNodeDetailsAsync(new(123), 124, default)); Assert.Null(await store.ReadNodeDetailsAsync(new(123, CatalogLinkDirection.Bases), 124, default));
    }

    [SqlStandFact]
    public async Task Share_uses_original_procedure_count_filters_protection_and_never_creates_Work_memberships()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); await Initialize(db, store);
        await db.ExecuteAsync("""
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 2, 0),
            (124, 2, 0);
            """);
        var prefs = new CatalogPreferences(null, CatalogGrouping.PersonType); await store.SavePreferencesAsync(prefs, new(null, CatalogGrouping.None), default);
        int type = Assert.Single(await db.QueryAsync<int>("Test.Type", """
            SELECT КодТипаДокумента
            FROM dbo.Документы
            WHERE КодДокумента = 123;
            """, null, default));
        var request = new CatalogShareRequest(CatalogPath.Root.With(CatalogAxis.Person, 2).With(CatalogAxis.Type, type), prefs, 2);
        var before = Assert.Single(await db.QueryAsync<int>("Test.WorkCount", """
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе;
            """, null, default));
        var receipt = await store.ShareAsync(request, default); Assert.Equal(CatalogWriteOutcome.Completed, receipt.Outcome); Assert.Equal(1, receipt.ChangedCount);
        Assert.Equal(0, (await store.ShareAsync(request, default)).ChangedCount);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.Grant", """
            SELECT COUNT (*)
            FROM dbo.ПраваДокументы
            WHERE КодДокумента = 123
            AND КодСотрудника = 2
            AND ТипПрав = 8;
            """, null, default)));
        Assert.Equal(before, Assert.Single(await db.QueryAsync<int>("Test.NoWorkWrite", """
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе;
            """, null, default)));
        await db.ExecuteAsync("""
            DELETE dbo.ПраваДокументы
            WHERE КодДокумента = 123
            AND КодСотрудника = 2;
            UPDATE dbo.Документы SET Защищен = 1
            WHERE КодДокумента = 123;
            """);
        Assert.Equal(0, (await store.ShareAsync(request, default)).ChangedCount);
        Assert.Equal(CatalogWriteOutcome.ContextChanged, (await store.ShareAsync(request with { Preferences = new(null, CatalogGrouping.PersonType, true) }, default)).Outcome);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.ProtectedGrant", """
            SELECT COUNT (*)
            FROM dbo.ПраваДокументы
            WHERE КодДокумента = 123
            AND КодСотрудника = 2;
            """, null, default)));
    }

    [SqlStandFact]
    public async Task Grouping_and_document_membership_match_original_procedures_on_populated_fixture()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); var previous = await Initialize(db, store);
        await db.ExecuteAsync("""
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 1, 0),
            (123, 2, 0),
            (124, 2, 0),
            (125, 3, 0);
            """);
        foreach (var grouping in Enum.GetValues<CatalogGrouping>()) foreach (bool sublevels in new[] { false, true })
        {
            var prefs = new CatalogPreferences(null, grouping, sublevels);
            Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(prefs, previous, default)).Outcome); previous = prefs;
            var root = await store.ReadChildrenAsync(CatalogPath.Root, prefs, new(), default);
            var legacyRoot = await db.QueryAsync<LegacyNode>("Test.LegacyTree", "EXEC dbo.sp_TreeSubNodes @Path;", new { Path = "|" }, default);
            Assert.Equal(legacyRoot.Select(x => x.Key).Order(), root.Items.Select(x => x.Path.Value).Order());
            var paths = new[] { CatalogPath.Root }.Concat(root.Items.Select(x => x.Path)).ToArray();
            foreach (var path in paths)
            {
                var expected = await db.QueryAsync<int>("Test.LegacyDocuments", """
                    EXEC dbo.sp_DocsList @Path,
                    @CodesOnly = 1;
                    """, new { Path = path.Value }, default);
                var actual = new List<int>();
                for (int offset = 0; ; offset += 100)
                { var page = await store.ReadDocumentsAsync(path, prefs, new(offset), default); actual.AddRange(page.Items.Select(x => x.DocumentId)); if (!page.HasMore) break; Assert.True(offset < 1000); }
                Assert.Equal(expected.Order(), actual.Order());
            }
        }
    }

    [SqlStandFact]
    public Task Nested_type_groups_match_original_tree_and_document_procedures() => CheckDeepHierarchy(false);

    [SqlStandFact]
    public Task Unnamed_type_groups_match_original_tree_and_document_procedures() => CheckDeepHierarchy(true);

    private async Task CheckDeepHierarchy(bool unnamedGroup)
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db); var previous = await Initialize(db, store);
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента IN (2, 3);
            INSERT dbo.ТипыДокументов (ТипДокумента, TypeDoc, Parent) VALUES ('DV-Catalog-deep', 'DV-Catalog-deep', 2);
            UPDATE dbo.Документы SET КодТипаДокумента = 2
            WHERE КодДокумента BETWEEN 1
            AND 125;
            UPDATE dbo.Документы SET КодТипаДокумента = (
                SELECT КодТипаДокумента
                FROM dbo.ТипыДокументов
                WHERE TypeDoc = 'DV-Catalog-deep')
            WHERE КодДокумента = 123;
            UPDATE dbo.Документы SET КодТипаДокумента = 3
            WHERE КодДокумента = 124;
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 1, 0),
            (123, 2, 0),
            (124, 2, 0),
            (125, 3, 0);
            """);
        if (unnamedGroup) await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET ТипДокумента = NULL,
            TypeDoc = NULL
            WHERE КодТипаДокумента = 1;
            """);
        foreach (var grouping in new[] { CatalogGrouping.Type, CatalogGrouping.PersonType, CatalogGrouping.TypePerson })
            foreach (bool sublevels in new[] { false, true })
            {
                var prefs = new CatalogPreferences(null, grouping, sublevels);
                Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(prefs, previous, default)).Outcome); previous = prefs;
                var pending = new Queue<CatalogPath>(); pending.Enqueue(CatalogPath.Root); var visited = new HashSet<string>();
                while (pending.TryDequeue(out var path))
                {
                    Assert.True(visited.Add(path.Value), $"Repeated catalog path {path.Value}"); Assert.True(visited.Count <= 128);
                    var expectedNodes = await db.QueryAsync<LegacyNode>("Test.LegacyDeepTree", "EXEC dbo.sp_TreeSubNodes @Path;", new { Path = path.Value }, default);
                    var actualNodes = await store.ReadChildrenAsync(path, prefs, new(), default);
                    Assert.False(actualNodes.HasMore);
                    Assert.Equal(expectedNodes.Select(x => x.Key).Order(), actualNodes.Items.Select(x => x.Path.Value).Order());
                    foreach (var node in actualNodes.Items) pending.Enqueue(node.Path);
                    var expectedDocs = await db.QueryAsync<int>("Test.LegacyDeepDocuments", """
                        EXEC dbo.sp_DocsList @Path,
                        @CodesOnly = 1;
                        """, new { Path = path.Value }, default);
                    var actualDocs = new List<int>();
                    for (int offset = 0; ; offset += 100)
                    {
                        var page = await store.ReadDocumentsAsync(path, prefs, new(offset), default);
                        actualDocs.AddRange(page.Items.Select(x => x.DocumentId)); if (!page.HasMore) break; Assert.True(offset < 1000);
                    }
                    Assert.Equal(expectedDocs.Order(), actualDocs.Order());
                }
                Assert.True(visited.Count > 3);
            }
    }

    private sealed class LegacyNode { public string Key { get; set; } = ""; }
    private static Task GrantAllOrganizationRole(Fixture db) => db.ExecuteAsync("""
        INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (11, 'DV-Catalog-fixture');
        INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (11, 1);
        """);
    private static async Task<CatalogPreferences> Initialize(Fixture db, SqlCatalogStore store)
    { await GrantAllOrganizationRole(db); var prefs = new CatalogPreferences(null, CatalogGrouping.None); Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(prefs, null, default)).Outcome); return prefs; }
}
