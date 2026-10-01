using DocView.Domain;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Shared free-search examples for SQL and simulation, including token recognition order and approved date formats.</summary>
public sealed class FreeSearchExecutionTests
{
    internal static readonly (FoundDocument Document, string EnglishType)[] Documents =
    [
        (new(1,"Alpha supply","Тестовый договор","MOTOR-123",new(2026,10,1)),"Test contract"),
        (new(2,"Alpha revised","Тестовый договор","NoA-123",new(2026,1,10)),"Test contract"),
        (new(3,"Beta bill","Тестовый счёт","2026-10-01",new(2026,10,2)),"Test invoice"),
        (new(4,"Gamma","Тестовый акт","00.00.2026",null),"Test certificate"),
        (new(5,"Literal_%[x]~","Тестовый договор","MÖ-1",new(2026,10,1)),"Test contract"),
        (new(6,"","Тестовый счёт","X125",new(2003,2,1)),"Test invoice")
    ];
    public static IEnumerable<object[]> Cases()
    {
        yield return ["MOTOR-123",new[]{1}]; yield return ["NoA-123",new[]{2}];
        yield return ["No.MOTOR-123",new[]{1}]; yield return ["№ NoA-123",new[]{2}];
        yield return ["от MOTOR-123",new[]{1}]; yield return ["from NoA-123",new[]{2}];
        yield return ["MOTOR-123 NoA-123",new[]{1,2}];
        yield return ["contract MOTOR-123",new[]{1}];
        yield return ["Alpha MOTOR-123",new[]{1}]; yield return ["Alpha revised",new[]{2}];
        yield return ["2026-10-01",new[]{1,5}]; yield return ["01.10.2026",new[]{1,5}];
        yield return ["№2026-10-01",new[]{3}]; yield return ["00.00.2026",new[]{4}];
        yield return ["01.02.03",Array.Empty<int>()]; yield return ["31.02.2026",Array.Empty<int>()];
        yield return ["2026-10-01 2026-01-10",new[]{2}];
        yield return ["contract 2026-10-01",new[]{1,5}];
        yield return ["Literal_%[x]~",new[]{5}]; yield return ["MO-1",new[]{5}];
        yield return ["%",Array.Empty<int>()]; // Added padding keeps legacy minimum source length while preserving literal matching.
        yield return ["01.01.0001",Array.Empty<int>()]; yield return ["01.01.9999",Array.Empty<int>()];
        yield return ["0001",new[]{1}];
        yield return [new string('%',4000),Array.Empty<int>()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task CatalogInterpretationPreservesApprovedLiteralAndDateSemantics(string value,int[] expected)
    {
        if(value.Length==1)value=" "+value;
        var store=new SimulatedFoundSearchStore(Documents.Select(x=>x.Document),englishTypeNames:Documents.ToDictionary(x=>x.Document.DocumentId,x=>x.EnglishType));
        await store.SearchCriteriaAsync(new([new FreeSearchCriterion(value)],FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Theory]
    [InlineData("2026-10-01",2026,10,1)][InlineData("01.10.2026",2026,10,1)]
    [InlineData("29.02.2024",2024,2,29)][InlineData("0001-01-01",1,1,1)]
    public void DatesAreCalendarValidatedAndCultureIndependent(string value,int year,int month,int day)
    { Assert.True(FreeSearchDate.TryParse(value,out var date)); Assert.Equal(new DateTime(year,month,day),date); }
    [Theory]
    [InlineData("00.00.2026")][InlineData("2026-02-29")][InlineData("2026/10/01")][InlineData("1.10.2026")][InlineData("01.02.03")]
    public void OtherDateLikeTextRemainsLiteral(string value) => Assert.False(FreeSearchDate.TryParse(value,out _));
}
