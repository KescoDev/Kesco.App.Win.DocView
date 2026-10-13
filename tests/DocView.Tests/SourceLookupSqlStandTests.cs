using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Search editor directories against original SQL views/triggers; all fixture changes roll back.</summary>
[Collection("SQL stand")]
public sealed class SourceLookupSqlStandTests
{
    [SqlStandFact]
    public async Task HistoricalEmployeesRemainSearchableAndSelectedNamesSurviveTheSearchStateBoundary()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET Состояние = 4,
            AccountDisabled = 1
            WHERE КодСотрудника = 2;
            """);
        var store = new SqlCatalogStore(db);
        var page = await store.ReadSearchEmployeesAsync(new("", preserveLiterals: true), new(), default);
        Assert.Contains(page.Items, x => x.Id == 2);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET Состояние = 5
            WHERE КодСотрудника = 2;
            """);
        Assert.DoesNotContain((await store.ReadSearchEmployeesAsync(new(""), new(), default)).Items, x => x.Id == 2);
        Assert.Equal(2, Assert.Single(await store.ReadSearchEmployeeNamesAsync([2, int.MaxValue], default)).Id);
        Assert.Empty((await store.ReadSearchEmployeesAsync(new("%_[]~", preserveLiterals: true), new(), default)).Items);
        var first = await store.ReadSearchEmployeesAsync(new(""), new(0, 1), default);
        var next = await store.ReadSearchEmployeesAsync(new(""), new(1, 1), default);
        Assert.True(first.HasMore); Assert.NotEqual(Assert.Single(first.Items).Id, Assert.Single(next.Items).Id);
    }

    [SqlStandFact]
    public async Task PersonHistoryIsExplicitOperatorScopedAndRepeatedSelectionDoesNotDuplicateIt()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            DELETE dbo.ЛицаИспользуемые
            WHERE КодСотрудника = 1
            AND КодЛица = 1;
            """);
        var store = new SqlCatalogStore(db);
        var person = Assert.Single(await store.ReadSearchPersonNamesAsync([1, int.MaxValue], default));
        var query = new RecentPersonSearch(person.Caption);
        Assert.DoesNotContain((await store.ReadRecentPersonsAsync(query, new(), default)).Items, x => x.Id == 1);
        Assert.True(await store.RememberSearchPersonAsync(1, default));
        Assert.True(await store.RememberSearchPersonAsync(1, default));
        Assert.False(await store.RememberSearchPersonAsync(int.MaxValue, default));
        Assert.Contains((await store.ReadRecentPersonsAsync(query, new(), default)).Items, x => x.Id == 1);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.RecentPersonCount",
            """
                SELECT COUNT (*)
                FROM dbo.ЛицаИспользуемые
                WHERE КодСотрудника = 1
                AND КодЛица = 1;
                """, null, default)));
        Assert.Empty((await store.ReadRecentPersonsAsync(new(""), new(), default)).Items);
        Assert.Empty((await store.ReadRecentPersonsAsync(new("%_[]~"), new(), default)).Items);
        // Removing history does not invalidate an already selected authorized person's caption.
        await db.ExecuteAsync("""
            DELETE dbo.ЛицаИспользуемые
            WHERE КодСотрудника = 1
            AND КодЛица = 1;
            """);
        Assert.Equal(person, Assert.Single(await store.ReadSearchPersonNamesAsync([1], default)));
    }

    [SqlStandFact]
    public async Task PrintedNamesPreserveExactVariantsDeduplicateAndEscapeLiteralFiltersAcrossPages()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.ПечатныеФормы (КодПечатнойФормы, КодТипаДокумента, ПечатнаяФорма, ПечатнаяФормаLat) VALUES (900101, 1,
                'DOCVIEW-LOOKUP-A', 'A'),
            (900102, 1, 'DOCVIEW-LOOKUP-A', 'A'),
            (900103, 1, 'DOCVIEW-LOOKUP-a', 'a'),
            (900104, 1, 'DOCVIEW-LOOKUP-A ', 'space'),
            (900105, 1, 'DOCVIEW-LOOKUP-%_[]~', 'literal');
            """);
        var store = new SqlCatalogStore(db);
        var first = await store.ReadPrintedFormsAsync(1, "DOCVIEW-LOOKUP-", new(0, 2), default);
        var second = await store.ReadPrintedFormsAsync(1, "DOCVIEW-LOOKUP-", new(2, 2), default);
        Assert.True(first.HasMore); Assert.False(second.HasMore);
        var names = first.Items.Concat(second.Items).ToArray();
        Assert.Equal(4, names.Length);
        Assert.Equal(new[] { "DOCVIEW-LOOKUP-%_[]~", "DOCVIEW-LOOKUP-A", "DOCVIEW-LOOKUP-A ", "DOCVIEW-LOOKUP-a" }, names.Select(x => x.Caption));
        Assert.Equal(900101, names.Single(x => x.Caption == "DOCVIEW-LOOKUP-A").Id);
        Assert.Equal(900105, Assert.Single((await store.ReadPrintedFormsAsync(null, "%_[]~", new(), default)).Items).Id);
        Assert.Empty((await store.ReadPrintedFormsAsync(int.MaxValue, "DOCVIEW-LOOKUP-", new(), default)).Items);
        Assert.Contains((await store.ReadPrintableTypesAsync("", new(), default)).Items, x => x.Id == 1);
    }

    [SqlStandFact]
    public async Task StorageRouteRevealsTheCorrectLazySiblingPageAndDoesNotFlattenDescendants()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.Хранилища (Хранилище, Parent) VALUES ('DOCVIEW-LOOKUP-root', NULL);
            """);
        int root = Assert.Single(await db.QueryAsync<int>("Test.LookupRoot",
            """
                SELECT КодХранилища
                FROM dbo.Хранилища
                WHERE Хранилище = 'DOCVIEW-LOOKUP-root';
                """, null, default));
        // Keep original hierarchy triggers active; insert each sibling through the supported DML path.
        for (int i = 0; i < 105; i++)
            await db.ExecuteAsync("""
                INSERT dbo.Хранилища (Хранилище, Parent) VALUES (@Name, @Parent);
                """, new { Name = $"DOCVIEW-LOOKUP-{i:D3}", Parent = root });
        var store = new SqlCatalogStore(db);
        var first = await store.ReadStorageChildrenAsync(root, new(0, 100), default);
        var second = await store.ReadStorageChildrenAsync(root, new(100, 100), default);
        Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore);
        Assert.Equal(5, second.Items.Count); Assert.False(second.HasMore);
        Assert.Equal(105, first.Items.Concat(second.Items).Select(x => x.Id).Distinct().Count());
        Assert.All(first.Items.Concat(second.Items), x => { Assert.Equal(root, x.ParentId); Assert.False(x.HasChildren); });
        int leaf = second.Items[^1].Id;
        var route = await store.ReadStorageRouteAsync(leaf, default);
        Assert.Equal(new[] { root, leaf }, route.Select(x => x.Entry.Id));
        Assert.True(route[0].Entry.HasChildren); Assert.Equal(100, route[1].SiblingOffset);
        Assert.Empty((await store.ReadStorageChildrenAsync(leaf, new(), default)).Items);
        Assert.Empty(await store.ReadStorageRouteAsync(int.MaxValue, default));
    }
}
