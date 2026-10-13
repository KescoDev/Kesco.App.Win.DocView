using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Actual authorized views, original signature triggers and found transactions; all fixture changes roll back.</summary>
[Collection("SQL stand")]
public sealed class DocumentCompletionSqlStandTests
{
    [SqlStandFact]
    public async Task CompletedEmployeeAndGroupsEntirePredicateAndRemainsParameterBounded()
    {
        await using var db=await Fixture.CreateAsync(); var store=new SqlFoundSearchStore(db);
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (125);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, 1, 1);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи, КодИзображенияДокумента)
            SELECT 124,
            1,
            2,
            КодИзображенияДокументаОсновного
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            """);
        async Task<int[]> Find(DocumentCompletionCriterion criterion)
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([123,124,125,139,140]),criterion],FoundSearchMode.Replace),default);
            return (await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId).ToArray();
        }
        Assert.Equal(new[]{124,125},await Find(new(true)));
        Assert.Equal(new[]{123},await Find(new(false)));
        Assert.Equal(new[]{124,125},await Find(new(true,[1,2])));
        Assert.Empty(await Find(new(true,[1,2],true)));
        Assert.Empty(await Find(new(true,[2,1],true)));
        Assert.Equal(new[]{124,125},await Find(new(true,[1,1],true)));
        Assert.Empty(await Find(new(true,[2])));
        Assert.Equal(new[]{124,125},await Find(new(true,Enumerable.Range(1,9995).ToArray())));
        Assert.Empty(await Find(new(true,Enumerable.Range(1,9995).ToArray(),true)));
    }

    [SqlStandFact]
    public async Task DamagedStatesRetainLegacyMembershipWithSeparateErrors()
    {
        await using var db=await Fixture.CreateAsync(); var store=new SqlFoundSearchStore(db);
        int empty=Assert.Single(await db.QueryAsync<int>("Test.EmptyDocument","""
            DECLARE @New TABLE (Id int);
            INSERT dbo.Документы (КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New
            SELECT КодТипаДокумента
            FROM dbo.Документы
            WHERE КодДокумента = 125;
            SELECT Id
            FROM @New;
            """,null,default));
        await db.ExecuteAsync("""
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, 1, 1);
            """);
        var complete=await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([empty,125]),new DocumentCompletionCriterion(true)],FoundSearchMode.Replace),default);
        Assert.Equal(2,complete!.Count); Assert.Equal(1,complete.MissingContentCount); Assert.Equal(1,complete.SignatureWithoutFormCount);
        var incomplete=await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([empty,125]),new DocumentCompletionCriterion(false)],FoundSearchMode.Intersect),default);
        Assert.Equal(1,incomplete!.Count); Assert.Equal(0,incomplete.MissingContentCount); Assert.Equal(1,incomplete.SignatureWithoutFormCount);
        Assert.Equal(125,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
    }
}
