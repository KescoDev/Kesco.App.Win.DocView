using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Checks real SQL escaping, list grouping and atomic set modes on rollback-only synthetic descriptions.</summary>
[Collection("SQL stand")]
public sealed class DescriptionSearchSqlStandTests
{
    [SqlStandFact]
    public async Task LiteralDescriptionListsPreserveAuthorizationAndFoundSetAlgebra()
    {
        await using var db=await Fixture.CreateAsync();
        foreach(var pair in DescriptionSearchTests.Descriptions)
            await db.ExecuteAsync("""
                UPDATE dbo.Документы SET Описание = @Description
                WHERE КодДокумента = @Id
                """,new{Id=pair.Key,Description=pair.Value});
        var store=new SqlFoundSearchStore(db);
        foreach(var example in DescriptionSearchTests.Cases())
        {
            string value=(string)example[0];
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5]),new DocumentDescriptionCriterion(value,(bool)example[1])],FoundSearchMode.Replace),default);
            Assert.Equal((int[])example[2],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await store.SearchAsync(new([1,2,3],FoundSearchMode.Replace),default);
        await store.SearchCriteriaAsync(new([new DocumentDescriptionCriterion("Alpha,Beta",true)],FoundSearchMode.Intersect),default);
        Assert.Equal(2,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([3,139]),new DocumentDescriptionCriterion("Beta,Alpha")],FoundSearchMode.Add),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
