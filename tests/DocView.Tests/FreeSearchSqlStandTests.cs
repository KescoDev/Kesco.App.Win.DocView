using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Actual catalog interpretation, normalization, found-set transaction and authorization on rollback-only metadata.</summary>
[Collection("SQL stand")]
public sealed class FreeSearchSqlStandTests
{
    [SqlStandFact]
    public async Task FreeInputUsesSameSemanticsAsSimulationInsideAtomicSearch()
    {
        await using var db=await Fixture.CreateAsync();
        foreach(var (document,english) in FreeSearchExecutionTests.Documents)
            await db.ExecuteAsync("""
                UPDATE dbo.Документы SET НазваниеДокумента = @Title,
                НомерДокумента = @Number,
                ДатаДокумента = @DocumentDate,
                КодТипаДокумента = (
                    SELECT КодТипаДокумента
                    FROM dbo.ТипыДокументов
                    WHERE TypeDoc = @English)
                WHERE КодДокумента = @DocumentId;
                """,new{document.Title,document.Number,document.DocumentDate,document.DocumentId,English=english});
        var store=new SqlFoundSearchStore(db);
        foreach(var example in FreeSearchExecutionTests.Cases())
        {
            string value=(string)example[0];if(value.Length==1)value=" "+value;
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5,6]),new FreeSearchCriterion(value)],FoundSearchMode.Replace),default);
            Assert.Equal((int[])example[1],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        // A visible numeric ID also searches the number; OR must remain inside this criterion's parentheses.
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([6]),new FreeSearchCriterion("125")],FoundSearchMode.Replace),default);
        Assert.Equal(6,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new FreeSearchCriterion("139")],FoundSearchMode.Replace),default);
        Assert.DoesNotContain((await store.ReadAsync(new(),default)).Items,x=>x.DocumentId==139);
    }
}
