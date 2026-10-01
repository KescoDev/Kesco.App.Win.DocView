using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Shared printed-form existence truth table for simulator and SQL; DIV-020 applies AND/OR to individual absences.</summary>
public sealed class PrintedFormSearchTests
{
    internal static readonly Dictionary<int,IReadOnlyList<SimulatedPrintedForm>> Forms = new()
    {
        [1]=[new(900001,"A"),new(900002,"B")], [2]=[new(900001,"A")], [3]=[new(900002,"B")],
        [4]=[], [5]=[new(900003,"O'Brien_%[x]~")], [6]=[new(900004,"ORDER")]
    };
    public static IEnumerable<object[]> Cases()
    {
        yield return [true,"A;B",true,new[]{1}]; yield return [true,"A;B",false,new[]{1,2,3}];
        yield return [false,"A;B",true,new[]{4,5,6}]; yield return [false,"A;B",false,new[]{2,3,4,5,6}];
        yield return [true,"",false,new[]{1,2,3,5,6}]; yield return [false,"",false,new[]{4}];
        yield return [true,"A;A",true,new[]{1,2}]; yield return [true,"A;Missing",true,Array.Empty<int>()];
        yield return [false,"A;Missing",true,new[]{3,4,5,6}]; yield return [false,"A;Missing",false,new[]{1,2,3,4,5,6}];
        yield return [true,"a ",false,new[]{1,2}]; yield return [true," A",false,Array.Empty<int>()];
        yield return [true,"%",false,Array.Empty<int>()]; yield return [true,"O'Brien_%[x]~",false,new[]{5}];
        yield return [false,"ORDER",false,new[]{1,2,3,4,5}];
        yield return [true,"LatinA",false,Array.Empty<int>()];
        yield return [true,";",false,Array.Empty<int>()]; yield return [false,";",true,new[]{1,2,3,4,5,6}];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task NamedFormsAndNegativeListsMatchApprovedSemantics(bool exists,string names,bool all,int[] expected)
    {
        var store=new SimulatedFoundSearchStore(Forms.Keys.Select(id=>new FoundDocument(id,"title","type","number",null)),printedForms:Forms);
        await store.SearchCriteriaAsync(new([new PrintedFormCriterion(exists,names,all)],FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Fact]
    public async Task AnyFormDoesNotRequireCatalogNameAndIgnoresOrdinaryImages()
    {
        var store=new SimulatedFoundSearchStore([new(1,"title","type","number",null),new(2,"title","type","number",null)],
            printedForms:new Dictionary<int,IReadOnlyList<SimulatedPrintedForm>>{[1]=[new(42,null)],[2]=[new(null,null),new(0,null)]});
        await store.SearchCriteriaAsync(new([new PrintedFormCriterion(true)],FoundSearchMode.Replace),default);
        Assert.Equal(1,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new PrintedFormCriterion(true,"anything")],FoundSearchMode.Replace),default);
        Assert.Empty((await store.ReadAsync(new(),default)).Items);
    }
    [Fact]
    public void XmlKeepsExactNamesAndBothQuantifiers()
    {
        var analyzer=new SearchXmlAnalyzer(new LegacySearchXmlAdapter());
        const string xml="<Options><Option name=\"ОтсутствуетПечатнаяФорма\" value=\" A;O&apos;Brien_%[x]~;ORDER\" mode=\"and\"/></Options>";
        var parsed=Assert.IsType<PrintedFormCriterion>(Assert.Single(analyzer.Analyze(xml,DateTime.Today).Criteria));
        Assert.False(parsed.Exists); Assert.True(parsed.RequireAll);
        Assert.Equal(" A;O'Brien_%[x]~;ORDER",parsed.Value); Assert.Equal(" A",parsed.Names[0]);
        Assert.Empty(new PrintedFormCriterion(true).Names);
        Assert.Equal(new[]{"",""},new PrintedFormCriterion(false,";").Names);
    }
    [Fact]
    public void NameCapacityAppliesBeforeProviderExecution()
    {
        Assert.Throws<ArgumentException>(()=>new PrintedFormCriterion(true,new string('x',4001)));
        Assert.Throws<ArgumentException>(()=>new PrintedFormCriterion(true,string.Join(';',Enumerable.Repeat("A",129))));
        var max=new PrintedFormCriterion(false,string.Join(';',Enumerable.Repeat("A",128)),true);
        Assert.Equal(128,max.Names.Count);
        Assert.Throws<ArgumentException>(()=>new FoundCriteriaSearch([max,new PrintedFormCriterion(true,"B")],FoundSearchMode.Replace));
    }
}
