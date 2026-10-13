using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Exercises type expansion through original catalog triggers, with rollback-only hierarchy/metadata changes.</summary>
[Collection("SQL stand")]
public sealed class DocumentTypeSearchSqlStandTests
{
    [SqlStandFact]
    public async Task CatalogHierarchyUnionAndMissingTypesMatchSimulatorWithoutChangingSchema()
    {
        await using var db=await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента = 2;
            """);
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента = 3;
            """);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET КодТипаДокумента = КодДокумента
            WHERE КодДокумента IN (1, 2, 3);
            """);
        var store=new SqlFoundSearchStore(db);
        foreach(var example in DocumentTypeSearchTests.Cases())
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3]),DocumentTypeSearchTests.Parse((string)example[0])],FoundSearchMode.Replace),default);
            Assert.Equal((int[])example[1],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        // The S relationship distinguishes an unnamed group from an ordinary root.
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET ТипДокумента = NULL
            WHERE КодТипаДокумента = 1;
            """);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3]),DocumentTypeSearchTests.Parse("1S")],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 2
            WHERE КодТипаДокумента = 3;
            """);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3]),DocumentTypeSearchTests.Parse("1SC")],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([2,139]),DocumentTypeSearchTests.Parse("1C")],FoundSearchMode.Replace),default);
        Assert.Equal(2,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        // XML table parameter avoids the 2100 scalar-parameter limit; most selections have no catalog row.
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([2]),new DocumentTypeCriterion(Enumerable.Range(1,9999).Select(id=>new DocumentTypeSelection(id)).ToArray())],FoundSearchMode.Replace),default);
        Assert.Equal(2,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
    }
}
