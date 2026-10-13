using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Exercises actual fax links, authorization and all found modes using rollback-only log rows.</summary>
[Collection("SQL stand")]
public sealed class IncomingFaxSearchSqlStandTests
{
    [SqlStandFact]
    public async Task RestoredQueryUsesExistingTablesIncomingDirectionAndAnyStatus()
    {
        await using var db=await Fixture.CreateAsync();
        Assert.Equal(0,Assert.Single(await db.QueryAsync<int>("Test.NoUdpSubscribers","""
            SELECT COUNT (*)
            FROM dbo.РегистрацияРассылки
            """,null,default)));
        foreach(var row in new (int Doc,int Direction,int Status,bool Link)[]{(1,1,0,true),(2,1,510,true),(3,2,0,true),(4,1,0,false),(139,1,0,true)})
        {
            await db.ExecuteAsync("""
                INSERT dbo.[log] (КодПапкиФаксов, Status, Direction, АдресОтправителя, АдресПолучателя, ВремяКонцаПередачи) VALUES (@Direction,
                    @Status, @Direction, 'synthetic sender', 'synthetic destination', '20261001');
                DECLARE @Fax int = CONVERT (int, SCOPE_IDENTITY ());
                IF @Link = 1
                INSERT dbo.Факсы_ИзображенияДокументов (КодФакса, КодИзображенияДокумента)
                SELECT TOP (1) @Fax,
                КодИзображенияДокумента
                FROM dbo.ИзображенияДокументов
                WHERE КодДокумента = @Doc;
                """,new{row.Doc,row.Direction,row.Status,row.Link});
        }
        var store=new SqlFoundSearchStore(db);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5,139,140]),new IncomingFaxCriterion()],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{1,2},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        await store.SearchAsync(new([2,3],FoundSearchMode.Replace),default);
        await store.SearchCriteriaAsync(new([new IncomingFaxCriterion()],FoundSearchMode.Intersect),default);
        Assert.Equal(new[]{2},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        await store.SearchCriteriaAsync(new([new IncomingFaxCriterion()],FoundSearchMode.Add),default);
        Assert.Equal(new[]{1,2},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
