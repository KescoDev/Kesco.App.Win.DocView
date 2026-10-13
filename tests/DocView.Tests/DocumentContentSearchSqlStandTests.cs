using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Verifies view-based existence, non-main images and retained integrity errors on rollback-only documents.</summary>
[Collection("SQL stand")]
public sealed class DocumentContentSearchSqlStandTests
{
    [SqlStandFact]
    public async Task PresenceChecksKeepAuthorizationAndDoNotUseMainImagePointer()
    {
        await using var db=await Fixture.CreateAsync();
        var added=await db.QueryAsync<int>("Test.ContentDocuments","""
            DECLARE @New TABLE (Id int);
            INSERT dbo.Документы (КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New
            SELECT КодТипаДокумента
            FROM dbo.Документы
            WHERE КодДокумента IN (1, 2);
            SELECT Id
            FROM @New
            ORDER BY Id;
            """,null,default);
        int formOnly=added[0],broken=added[1];
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (1),
            (@FormOnly);
            UPDATE dbo.Документы SET КодИзображенияДокументаОсновного = NULL
            WHERE КодДокумента = 125;
            """,new{FormOnly=formOnly});
        var store=new SqlFoundSearchStore(db);
        async Task Check(DocumentContentKind kind,bool exists,int[] expected,int missing)
        {
            var receipt=await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,125,formOnly,broken,139,140]),new DocumentContentCriterion(kind,exists)],FoundSearchMode.Replace),default);
            Assert.Equal(expected.Order(),(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
            Assert.Equal(missing,receipt!.MissingContentCount);
        }
        await Check(DocumentContentKind.ElectronicForm,true,[1,formOnly],0);
        await Check(DocumentContentKind.ElectronicForm,false,[125,broken],1);
        await Check(DocumentContentKind.Image,true,[1,125],0);
        await Check(DocumentContentKind.Image,false,[formOnly,broken],1);
    }
}
