using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Existence predicates retain legacy matches and independent corruption diagnostics.</summary>
public sealed class DocumentContentSearchTests
{
    [Theory]
    [InlineData("ЭлФорма",1,3)]
    [InlineData("ЭлФормаОтсутствует",2,4)]
    [InlineData("Image.Изображение",2,3)]
    [InlineData("ИзображениеОтсутствует",1,4)]
    [InlineData("Image.ИзображениеОтсутствует",1,4)]
    public async Task XmlPresenceUsesContentFactsAndDoesNotHideBrokenRows(string name,int first,int second)
    {
        var facts=new Dictionary<int,DocumentCompletionSnapshot>
        { [1]=new(true,[],[]),[2]=new(false,[],[[]]),[3]=new(true,[],[[]]),[4]=new(false,[],[]) };
        var store=new SimulatedFoundSearchStore(facts.Keys.Select(id=>new FoundDocument(id,"title","type","number",null)),completionSnapshots:facts);
        var analysis=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze($"<Options><Option name=\"{name}\"/></Options>",DateTime.Today);
        var receipt=await store.SearchCriteriaAsync(new(analysis.Criteria,FoundSearchMode.Replace),default);
        Assert.Equal(new[]{first,second},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        Assert.Equal(second==4 ? 1 : 0,receipt!.MissingContentCount);
    }
    [Fact]
    public void UnsupportedImageSubfiltersRemainExplicitlyReviewable()
    {
        var result=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options><Option name=\"Image.Изображение\"/><Option name=\"Image.ИзмененоХранилище\" min=\"1024\"/></Options>",DateTime.Today);
        Assert.IsType<DocumentContentCriterion>(Assert.Single(result.Criteria));
        Assert.NotNull(result.Review[1].Problem);
        Assert.Throws<ArgumentOutOfRangeException>(()=>new DocumentContentCriterion((DocumentContentKind)99,true));
    }
}
