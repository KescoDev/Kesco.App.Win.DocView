using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real RL-function/trigger/search/found transaction contracts on rollback-only synthetic metadata.</summary>
[Collection("SQL stand")]
public sealed class DocumentTextSearchSqlStandTests
{
    [SqlStandFact]
    public async Task TextSearchUsesStoredCopiesTypeFallbackAndParenthesizedConjunction()
    {
        await using var db=await Fixture.CreateAsync();
        foreach(var document in DocumentTextSearchTests.Documents)
            await db.ExecuteAsync("""
                UPDATE dbo.Документы SET НазваниеДокумента = @Title,
                НомерДокумента = @Number
                WHERE КодДокумента = @DocumentId
                """,document);
        var store=new SqlFoundSearchStore(db);
        foreach(var (criterion,expected) in DocumentTextSearchTests.Cases())
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5,6]),criterion],FoundSearchMode.Replace),default);
            var page=await store.ReadAsync(new(),default);
            var actual=page.Items.Select(x=>x.DocumentId).ToArray();
            if(expected.Contains(3)) Assert.Equal("Тестовый договор",page.Items.Single(x=>x.DocumentId==3).Title);
            Assert.Equal(expected,actual);
        }
        Assert.Equal(0,(await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1]),new DocumentTextCriterion(DocumentTextField.Title,"Test contract")],FoundSearchMode.Replace),default))!.Count);
        Assert.Equal(0,(await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([4]),new DocumentTextCriterion(DocumentTextField.Number,"AB",DocumentTextPosition.PrefixOrSuffix)],FoundSearchMode.Replace),default))!.Count);
        Assert.Equal(0,(await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([139,140]),new DocumentTextCriterion(DocumentTextField.Title,"")],FoundSearchMode.Replace),default))!.Count);
    }

    [SqlStandFact]
    public async Task DIV012PureEquivalenceAgreesWithCurrentDatabaseFunction()
    {
        await using var db=await Fixture.CreateAsync();
        const string characters="ЁКЕНХВАРОСМТŠŽÕÖÔÄÀÂÜÙÛËÉÈÊÎÏÇŸŇ";
        foreach(string value in new[]{characters,characters.ToLowerInvariant()," MÖ-1_%[]~'\t Ж  "})
        {
            string actual=Assert.Single(await db.QueryAsync<string>("Test.SearchEquivalence","""
                SELECT Инвентаризация.dbo.fn_ReplaceRusLat (@Value)
                """,new{Value=value},default));
            Assert.Equal(actual,DocumentSearchEquivalence.Normalize(value));
        }
    }
}
