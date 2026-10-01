using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Shared literal description contract for simulation and SQL, including legacy list quantifiers.</summary>
public sealed class DescriptionSearchTests
{
    internal static readonly Dictionary<int,string> Descriptions = new()
    {
        [1] = "Alpha O'Brien_%[x]~", [2] = "Alpha Beta", [3] = "Beta", [4] = "АВ-123", [5] = ""
    };
    public static IEnumerable<object[]> Cases()
    {
        yield return ["Alpha,Beta",false,new[]{1,2,3}];
        yield return ["Alpha,Beta",true,new[]{2}];
        yield return ["alpha",false,new[]{1,2}];
        yield return ["O'Brien_%[x]~",false,new[]{1}];
        yield return ["%",false,new[]{1}];
        yield return ["[x]",false,new[]{1}];
        yield return ["Alpha ",false,new[]{1,2}];
        yield return [" Alpha",false,Array.Empty<int>()];
        yield return ["AB-123",false,Array.Empty<int>()];
        yield return ["АВ-123",false,new[]{4}];
        yield return [new string('%',4000),false,Array.Empty<int>()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task DescriptionUsesLiteralSubstringsWithoutTitleNormalization(string value,bool all,int[] expected)
    {
        var store=new SimulatedFoundSearchStore(Descriptions.Keys.Select(id=>new FoundDocument(id,"title","type","number",null)),descriptions:Descriptions);
        await store.SearchCriteriaAsync(new([new DocumentDescriptionCriterion(value,all)],FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Theory]
    [InlineData("")][InlineData(",Alpha")][InlineData("Alpha,,Beta")][InlineData("Alpha,")]
    public void BrokenListsCannotSilentlyDropEntries(string value) => Assert.Throws<ArgumentException>(()=>new DocumentDescriptionCriterion(value));

    [Fact]
    public void XmlPreservesOriginalWhitespacePunctuationAndReviewsInvalidWholeCondition()
    {
        var analyzer=new SearchXmlAnalyzer(new LegacySearchXmlAdapter());
        var result=analyzer.Analyze("<Options><Option name=\"Описание\" value=\" Alpha,O'Brien_%[x]~\" mode=\"AND\"/></Options>",DateTime.Today);
        var criterion=Assert.IsType<DocumentDescriptionCriterion>(Assert.Single(result.Criteria));
        Assert.True(criterion.RequireAll); Assert.Equal(" Alpha,O'Brien_%[x]~",criterion.Value);
        Assert.Equal(new[]{" Alpha","O'Brien_%[x]~"},criterion.Terms);
        var broken=analyzer.Analyze("<Options><Option name=\"Описание\" value=\"Alpha,,Beta\"/></Options>",DateTime.Today);
        Assert.Empty(broken.Criteria); Assert.NotNull(Assert.Single(broken.Review).Problem);
    }

    [Fact]
    public void LimitsApplyToIndividualInputsAndWholeQuery()
    {
        Assert.Throws<ArgumentException>(()=>new DocumentDescriptionCriterion(new string('x',4001)));
        Assert.Throws<ArgumentException>(()=>new DocumentDescriptionCriterion(string.Join(',',Enumerable.Repeat("x",129))));
        var max=new DocumentDescriptionCriterion(string.Join(',',Enumerable.Repeat("x",128)));
        Assert.Equal(128,max.Terms.Count);
        Assert.Throws<ArgumentException>(()=>new FoundCriteriaSearch([max,new DocumentDescriptionCriterion("x")],FoundSearchMode.Replace));
    }
}
