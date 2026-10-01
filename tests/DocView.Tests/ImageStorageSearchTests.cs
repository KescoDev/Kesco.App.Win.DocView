using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Storage truth tables cover nested locations, document-wide exclusions and DIV-022 empty selections.</summary>
public sealed class ImageStorageSearchTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return [1,false,false,new[]{1,4}];
        yield return [1,true,false,new[]{1,2,3,4}];
        yield return [2,true,false,new[]{2,3,4}];
        yield return [0,false,false,new[]{1,2,3,4}];
        yield return [999999999,true,false,Array.Empty<int>()];
        yield return [999999999,false,false,Array.Empty<int>()];
        yield return [1,false,true,new[]{2,3,5}];
        yield return [2,false,true,new[]{1,3,5}];
        yield return [0,false,true,new[]{5}];
        yield return [999999999,false,true,new[]{1,2,3,4,5}];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task MatchesPlacementFacts(int id,bool descendants,bool excluded,int[] expected)
    {
        var store=CreateStore();
        await store.SearchCriteriaAsync(new([new ImageStorageCriterion(id,descendants,excluded)],FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Fact]
    public async Task MissingSubtreeRespectsAllFoundModesAndOppositeConditions()
    {
        var store=CreateStore();
        foreach(var mode in Enum.GetValues<FoundSearchMode>())
        {
            await store.SearchAsync(new([1,2],FoundSearchMode.Replace),default);
            await store.SearchCriteriaAsync(new([new ImageStorageCriterion(999999999,true)],mode),default);
            Assert.Equal(mode==FoundSearchMode.Add?new[]{1,2}:[],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await store.SearchCriteriaAsync(new([new ImageStorageCriterion(1,true),new ImageStorageCriterion(1,excluded:true)],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Theory]
    [InlineData("",0)]
    [InlineData("0",0)]
    [InlineData("0002",2)]
    public void XmlRetainsAnyStorageAndLeadingZeroSemantics(string value,int id)
    {
        var result=Analyze($"<Option name=\"Image.Хранилище\" value=\"{value}\" subnodes=\"TRUE\"/>");
        var criterion=Assert.IsType<ImageStorageCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(id,criterion.StorageId); Assert.True(criterion.Descendants);
    }
    [Theory]
    [InlineData("-1")]
    [InlineData("garbage")]
    [InlineData("1,2")]
    [InlineData(" 1")]
    [InlineData("1000000000")]
    public void MalformedIdsRequireReviewInsteadOfBroadening(string value)
    {
        var result=Analyze($"<Option name=\"Image.Хранилище\" value=\"{value}\"/>");
        Assert.Empty(result.Criteria); Assert.NotNull(Assert.Single(result.Review).Problem);
    }
    [Fact]
    public void NegativeIgnoresLegacySubnodesAndDuplicatePositiveNeedsReview()
    {
        var negative=Assert.IsType<ImageStorageCriterion>(Assert.Single(Analyze("<Option name=\"Image.НеВХранилище\" value=\"1\" subnodes=\"true\"/>").Criteria));
        Assert.True(negative.Excluded); Assert.False(negative.Descendants);
        var duplicate=Analyze("<Option name=\"Image.Хранилище\" value=\"1\"/><Option name=\"Image.Хранилище\" value=\"2\"/>");
        Assert.Empty(duplicate.Criteria); Assert.All(duplicate.Review,row=>Assert.NotNull(row.Problem));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new ImageStorageCriterion(-1));
        Assert.Throws<ArgumentException>(()=>new ImageStorageCriterion(1,true,true));
    }
    private static DocView.Application.SearchXmlAnalysis Analyze(string options)=>
        new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options>"+options+"</Options>",DateTime.Today);
    private static SimulatedFoundSearchStore CreateStore()=>new(
        Enumerable.Range(1,6).Select(id=>new FoundDocument(id,"document","type","number",null)),
        imageStorages:new Dictionary<int,IReadOnlyList<int>>{[1]=[1],[2]=[2],[3]=[3],[4]=[1,2],[5]=[0],[6]=[]},
        storageCatalog:[new(1,1,6),new(2,2,5),new(3,3,4)]);
}
