using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>DIV-018 captures every distinct selector without the legacy first-ID-wins loss.</summary>
public sealed class DocumentTypeSearchTests
{
    internal static SearchXmlAnalyzer Analyzer() => new(new LegacySearchXmlAdapter());
    internal static DocumentTypeCriterion Parse(string value) => Assert.IsType<DocumentTypeCriterion>(Assert.Single(
        Analyzer().Analyze($"<Options><Option name=\"ТипДокумента\" value=\"{value}\" mode=\"and\"/></Options>", DateTime.Today).Criteria));
    public static IEnumerable<object[]> Cases()
    {
        yield return ["1",new[]{1}]; yield return ["1C",new[]{1,2,3}];
        yield return ["1,1C",new[]{1,2,3}]; yield return ["1C,1",new[]{1,2,3}];
        yield return ["1S",new[]{1}]; yield return ["2S",new[]{2,3}];
        yield return ["2SC",new[]{2,3}]; yield return ["2C",new[]{2}];
        yield return ["2,2SC",new[]{2,3}]; yield return ["2SC,2",new[]{2,3}];
        yield return ["0002sc",new[]{2,3}]; yield return ["1,3",new[]{1,3}];
        yield return ["999999C",Array.Empty<int>()]; yield return ["999999SC",Array.Empty<int>()];
        yield return ["999999",Array.Empty<int>()]; yield return ["999999S,1",new[]{1}];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TypeSelectorsUnionExistingRootsAndMissingRootsMatchNothing(string value,int[] expected)
    {
        var store=new SimulatedFoundSearchStore(Enumerable.Range(1,3).Select(id=>new FoundDocument(id,"title","type","number",null)),
            typeCatalog:[new(1,null),new(2,1),new(3,1)],documentTypes:new Dictionary<int,int>{{1,1},{2,2},{3,3}});
        await store.SearchCriteriaAsync(new([Parse(value)],FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Fact]
    public async Task UnnamedGroupsExpandToChildrenAndDescendantsCanExtendBelowSimilarRoots()
    {
        var store=new SimulatedFoundSearchStore(Enumerable.Range(1,4).Select(id=>new FoundDocument(id,"title","type","number",null)),
            typeCatalog:[new(1,null,true),new(2,1),new(3,1),new(4,2)],documentTypes:Enumerable.Range(1,4).ToDictionary(x=>x));
        await store.SearchCriteriaAsync(new([Parse("1S")],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        await store.SearchCriteriaAsync(new([Parse("2SC")],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3,4},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Theory]
    [InlineData("")][InlineData("0")][InlineData("1,")][InlineData("1,broken")][InlineData("1CS")]
    [InlineData("-1")][InlineData("1 CC")][InlineData("1000000000")]
    public void MalformedSelectorsRequireReviewOfTheWholeCondition(string value)
    {
        var analysis=Analyzer().Analyze($"<Options><Option name=\"ТипДокумента\" value=\"{value}\"/></Options>",DateTime.Today);
        Assert.Empty(analysis.Criteria); Assert.NotNull(Assert.Single(analysis.Review).Problem);
    }
    [Fact]
    public void ExactDuplicatesAreRemovedButBroaderSelectionsSurviveInEitherOrder()
    {
        var plain=new DocumentTypeSelection(1);
        var children=new DocumentTypeSelection(1,descendants:true);
        var similar=new DocumentTypeSelection(1,similar:true);
        var both=new DocumentTypeSelection(1,similar:true,descendants:true);
        DocumentTypeSelection[] original=[plain,children,similar,both,plain];
        var criterion=new DocumentTypeCriterion(original);
        Assert.Equal(4,criterion.Selections.Count);
        Assert.True(criterion.Selections.ToHashSet().SetEquals(new DocumentTypeCriterion(original.Reverse().ToArray()).Selections));
        original[0]=new(2);
        Assert.Equal(1,criterion.Selections[0].TypeId);
    }
    [Fact]
    public void InvalidOrUnboundedInputsCannotReachCatalogResolution()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>new DocumentTypeSelection(0));
        Assert.Throws<ArgumentException>(()=>new DocumentTypeCriterion([]));
        Assert.Throws<ArgumentException>(()=>new DocumentTypeCriterion([null!]));
        Assert.Throws<ArgumentException>(()=>new DocumentTypeCriterion(Enumerable.Repeat(new DocumentTypeSelection(1),10001).ToArray()));
    }
}
