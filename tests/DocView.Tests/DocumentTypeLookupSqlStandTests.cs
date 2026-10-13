using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original type catalog/trigger mapping; all fixture fact changes are rollback-only and no settings are initialized.</summary>
[Collection("SQL stand")]
public sealed class DocumentTypeLookupSqlStandTests
{
    [SqlStandFact]
    public async Task Named_type_pages_names_and_locate_are_read_only_without_catalog_settings()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db);
        // Startup now correctly preserves original settings initialization; isolate the absent-settings case within rollback.
        await db.ExecuteAsync("""
            DELETE dbo.Настройки
            WHERE SID = SUSER_SID ();
            """);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.NoInitialSettings", """
            SELECT COUNT (*)
            FROM dbo.Настройки
            WHERE SID = SUSER_SID ();
            """, null, default)));
        var all = await store.ReadTypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(), default); Assert.Equal(new[] { 1, 2, 3 }, all.Items.Select(x => x.Id).Order());
        Assert.Equal(0, await store.LocateTypeLookupAsync(2, default)); Assert.Null(await store.LocateTypeLookupAsync(999, default));
        Assert.Equal(new[] { 1, 2 }, (await store.ReadTypeNamesAsync([1, 2, 999], default)).Select(x => x.Id).Order());
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET ТипДокумента = N'Type_%[x]~ O''Brien',
            TypeDoc = N'Type_%[x]~ O''Brien'
            WHERE КодТипаДокумента = 3;
            """);
        Assert.Equal(3, Assert.Single((await store.ReadTypeLookupAsync(DocumentTypeLookupSection.All, null, "_%[x]~", new(), default)).Items).Id);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.NoLookupSettings", """
            SELECT COUNT (*)
            FROM dbo.Настройки
            WHERE SID = SUSER_SID ();
            """, null, default)));
    }
    [SqlStandFact]
    public async Task Children_and_similar_match_original_DocTypeDALC_parent_and_unnamed_group_predicates()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlCatalogStore(db);
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента IN (2, 3);
            """);
        Assert.Equal(new[] { 2, 3 }, (await store.ReadTypeLookupAsync(DocumentTypeLookupSection.Children, 1, "", new(), default)).Items.Select(x => x.Id).Order());
        Assert.Empty((await store.ReadTypeLookupAsync(DocumentTypeLookupSection.Similar, 2, "", new(), default)).Items);
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET ТипДокумента = NULL,
            TypeDoc = NULL
            WHERE КодТипаДокумента = 1;
            """);
        Assert.DoesNotContain((await store.ReadTypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(), default)).Items, x => x.Id == 1);
        var reference = await db.QueryAsync<int>("Test.SourceSynonyms", """
            SELECT КодТипаДокумента
            FROM dbo.ТипыДокументов
            WHERE Parent = (
                SELECT Parent.КодТипаДокумента
                FROM dbo.ТипыДокументов Child
                LEFT
                JOIN dbo.ТипыДокументов Parent ON Parent.КодТипаДокумента = Child.Parent
                WHERE Child.КодТипаДокумента = 2
                AND Child.Parent IS NOT NULL
                AND Parent.ТипДокумента IS NULL)
            AND Parent IS NOT NULL
            AND КодТипаДокумента <> 2
            ORDER BY КодТипаДокумента;
            """, null, default);
        Assert.Equal(reference, (await store.ReadTypeLookupAsync(DocumentTypeLookupSection.Similar, 2, "", new(), default)).Items.Select(x => x.Id).Order());
        Assert.Equal(3, Assert.Single(reference)); Assert.Empty((await store.ReadTypeNamesAsync([999], default)));
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 2,
            ТипДокумента = NULL,
            TypeDoc = NULL
            WHERE КодТипаДокумента = 3;
            """);
        Assert.True(await store.HasTypeChildrenAsync(2, default)); Assert.Empty((await store.ReadTypeLookupAsync(DocumentTypeLookupSection.Children, 2, "", new(), default)).Items);
    }
}
