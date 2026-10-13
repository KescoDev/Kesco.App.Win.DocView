using DocView.Domain;
using DocView.Application;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Executes every editor family through actual authorized SQL plus targeted found-membership invariants; rollback-only stand.</summary>
[Collection("SQL stand")]
public sealed class ExtendedSearchSqlStandTests
{
    [SqlStandFact]
    public async Task EveryUserFacingCriterionExecutesAgainstTheUnchangedLegacyTables()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        foreach (var sample in SearchCriteriaEditorTests.CatalogCases())
        {
            string name = (string)sample[0];
            var analysis = SearchCriteriaEditorTests.Analyzer.Analyze(SearchCriteriaEditorTests.Sample(name), SearchCriteriaEditorTests.Today);
            Assert.All(analysis.Review, x=>Assert.Null(x.Problem));
            if (name is "Message.Incoming.Chief" or "Message.Incoming.Employee")
            {
                // The source schema export has no hierarchy views; assert explicit unavailable behavior, never synthesize them.
                await store.SearchAsync(new([1],FoundSearchMode.Replace),default);
                await Assert.ThrowsAsync<FoundSearchDependencyException>(() => store.SearchCriteriaAsync(new(analysis.Criteria,FoundSearchMode.Replace),default));
                Assert.Equal(1,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId); continue;
            }
            var receipt = await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3]), ..analysis.Criteria],FoundSearchMode.Replace),default);
            Assert.NotNull(receipt); Assert.InRange(receipt.Count,0,3);
            var page = await store.ReadAsync(new(),default);
            Assert.Equal(receipt.Count,page.Items.Count); Assert.All(page.Items,row=>Assert.Contains(row.DocumentId,new[]{1,2,3}));
        }
    }
    [SqlStandFact]
    public async Task RemovingMembershipNeverDeletesDocumentsOtherOperatorsResultsOrWork()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await store.SearchAsync(new([1,2],FoundSearchMode.Replace),default);
        // The original INSTEAD OF INSERT forces the current SID even on the base table; create the other-owner fixture via UPDATE.
        await db.ExecuteAsync("""
            INSERT dbo.vwДокументыНайденные (КодДокумента) VALUES (3);
            UPDATE dbo.ДокументыНайденные SET КодСотрудника = 2,
            КодДокумента = 1
            WHERE КодСотрудника = 1
            AND КодДокумента = 3;
            """);
        int count = Assert.Single(await db.QueryAsync<int>("Test.WorkCount","""
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе
            WHERE КодДокумента = 1
            """,null,default));
        Assert.Equal(1,(await store.RemoveAsync(1,default))!.Count);
        Assert.Equal(2,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        Assert.Equal(1,(await store.RemoveAsync(1,default))!.Count);
        Assert.Equal(1,Assert.Single(await db.QueryAsync<int>("Test.OtherFound","""
            SELECT COUNT (*)
            FROM dbo.ДокументыНайденные
            WHERE КодДокумента = 1
            AND КодСотрудника = 2
            """,null,default)));
        Assert.Equal(1,Assert.Single(await db.QueryAsync<int>("Test.DocumentExists","""
            SELECT COUNT (*)
            FROM dbo.Документы
            WHERE КодДокумента = 1
            """,null,default)));
        Assert.Equal(count,Assert.Single(await db.QueryAsync<int>("Test.WorkPreserved","""
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе
            WHERE КодДокумента = 1
            """,null,default)));
    }
}
