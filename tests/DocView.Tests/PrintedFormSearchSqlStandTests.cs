using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real authorized image/catalog views and original image triggers; all added metadata rolls back.</summary>
[Collection("SQL stand")]
public sealed class PrintedFormSearchSqlStandTests
{
    [SqlStandFact]
    public async Task PrintedFormNamesAndIndividualAbsencesMatchSimulatorAndRetainAuthorization()
    {
        await using var db=await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.ПечатныеФормы (КодПечатнойФормы, КодТипаДокумента, ПечатнаяФорма, ПечатнаяФормаLat) VALUES (900001, 1,
                'A', 'LatinA'),
            (900002, 1, 'B', 'LatinB'),
            (900003, 1, 'O''Brien_%[x]~', 'LatinLiteral'),
            (900004, 1, 'ORDER', 'LatinOrder');
            UPDATE dbo.ИзображенияДокументов SET КодПечатнойФормы = CASE КодДокумента WHEN 1 THEN 900001 WHEN 2 THEN 900001 WHEN 3 THEN 900002 WHEN 5 THEN 900003 WHEN 6 THEN 900004
            END
            WHERE КодДокумента IN (1, 2, 3, 4, 5, 6);
            INSERT dbo.ИзображенияДокументов (КодДокумента, Сохранил, КодХранилища, ТипИзображения, Страниц, Размер, Изменил,
                Изменено, КодПечатнойФормы)
            SELECT КодДокумента,
            Сохранил,
            КодХранилища,
            ТипИзображения,
            Страниц,
            Размер,
            Изменил,
            Изменено,
            900002
            FROM dbo.ИзображенияДокументов
            WHERE КодДокумента = 1;
            """);
        var store=new SqlFoundSearchStore(db);
        foreach(var example in PrintedFormSearchTests.Cases())
        {
            var form=new PrintedFormCriterion((bool)example[0],(string)example[1],(bool)example[2]);
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5,6]),form],FoundSearchMode.Replace),default);
            Assert.Equal((int[])example[3],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([4,139]),new PrintedFormCriterion(false,"A;B",true)],FoundSearchMode.Replace),default);
        Assert.Equal(4,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2]),new PrintedFormCriterion(true,"A")],FoundSearchMode.Add),default);
        await store.SearchCriteriaAsync(new([new PrintedFormCriterion(false,"B")],FoundSearchMode.Intersect),default);
        Assert.Equal(new[]{2,4},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
