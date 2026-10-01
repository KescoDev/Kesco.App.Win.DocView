using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Image-log semantics and atomic review of grouped filters; no actual transport is invoked.</summary>
public sealed class DistributionSearchTests
{
    private static readonly DateTime Day = new(2026,10,1);
    private static SearchXmlAnalyzer Analyzer() => new(new LegacySearchXmlAdapter());
    [Theory]
    [InlineData("Send", 9, false)] [InlineData("Email", 1, false)] [InlineData("Download", 2, false)]
    [InlineData("Print", 4, false)] [InlineData("Fax", 8, false)]
    [InlineData("NotSend", 9, true)] [InlineData("NotEmail", 1, true)] [InlineData("NotDownload", 2, true)]
    [InlineData("NotPrint", 4, true)] [InlineData("NotFax", 8, true)]
    public void RepairedFamiliesBecomeOneExecutableGroup(string name, int mask, bool negative)
    {
        var result = Analyzer().Analyze($"<Options><Option name='Image.{name}'/></Options>", Day);
        var criterion = Assert.IsType<ImageDistributionCriterion>(Assert.Single(result.Criteria));
        Assert.Equal((ImageDistributionChannel)mask, criterion.Channels); Assert.Equal(negative, criterion.Negated);
        Assert.Null(Assert.Single(result.Review).Problem); Assert.Empty(criterion.Employees);
    }

    [Theory]
    [InlineData("<Option name='Image.SpreadOutHow' value='16'/>")]
    [InlineData("<Option name='Image.SpreadOutHow' value='bad'/>")]
    [InlineData("<Option name='Image.SpreadOutHow' value='8'/><Option name='Image.SpreadOutWho' value='bad'/>")]
    [InlineData("<Option name='Image.SpreadOutHow' value='8'/><Option name='Image.SpreadOutWhen' min='bad'/>")]
    [InlineData("<Option name='Image.SpreadOutHow' value='8'/><Option name='Image.SpreadOutHow' value='1'/>")]
    [InlineData("<Option name='Image.SpreadOutWho' value='1'/>")]
    public void InvalidSubconditionCannotDisappearWhileParentExecutes(string group)
    {
        var result = Analyzer().Analyze($"<Options>{group}<Option name='КодДокумента' value='1'/></Options>", Day);
        Assert.True(result.CanExecute); Assert.IsType<DocumentIdsCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(2, result.Review.Count); Assert.NotNull(result.Review[0].Problem); Assert.Null(result.Review[1].Problem);
    }

    [Fact]
    public void ZeroMaskMeansAnyChannelAndEmptyDateDoesNotMeanMissingEventDate()
    {
        var result = Analyzer().Analyze("<Options><Option name='Image.NotSpreadOutHow' value='0'/><Option name='Image.NotSpreadOutWhen'/></Options>", Day);
        var criterion = Assert.IsType<ImageDistributionCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(ImageDistributionChannel.All, criterion.Channels); Assert.Null(criterion.From); Assert.Null(criterion.Until);
    }

    private static SimulatedFoundSearchStore Store() => new(
        Enumerable.Range(1,6).Select(id => new FoundDocument(id,"synthetic","type","",null)), distributionEvents:
        [
            new(1,10,ImageDistributionChannel.Fax,1,Day,"target"), new(1,10,ImageDistributionChannel.Fax,2,Day,"target"),
            new(2,20,ImageDistributionChannel.Fax,1,Day,"target"), new(2,21,ImageDistributionChannel.Fax,2,Day,"target"),
            new(3,30,ImageDistributionChannel.Fax,1,Day,"target"), new(3,30,ImageDistributionChannel.Email,2,Day,"target"),
            new(5,50,ImageDistributionChannel.Fax,1,Day,"target",Successful:false),
            new(5,50,ImageDistributionChannel.Fax,1,Day,"target",Outgoing:false),
            new(6,60,ImageDistributionChannel.Email,1,Day,"target")
        ]);

    [Fact]
    public async Task DIV010FaxExcludesEmailFailureAndIncomingAndNegationUsesIdenticalFilters()
    {
        var store = Store();
        async Task<int[]> Find(bool negated)
        {
            await store.SearchCriteriaAsync(new([new ImageDistributionCriterion(ImageDistributionChannel.Fax,negated)], FoundSearchMode.Replace), default);
            return (await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId).ToArray();
        }
        var positive = await Find(false);
        var negative = await Find(true);
        Assert.Equal([1,2,3],positive); Assert.Equal([4,5,6],negative);
        await store.SearchCriteriaAsync(new([new ImageDistributionCriterion(ImageDistributionChannel.Email,false)],FoundSearchMode.Replace),default);
        Assert.Equal([3,6],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }

    [Fact]
    public async Task EveryEmployeeRequiresTheSameImageAndChannelWithSharedDateAndDestination()
    {
        var store=Store();
        async Task<int[]> Find(bool negative,DateTime until)
        {
            await store.SearchCriteriaAsync(new([new ImageDistributionCriterion(ImageDistributionChannel.Fax|ImageDistributionChannel.Email,
                negative,[1,2],true,Day,until,"tar")],FoundSearchMode.Replace),default);
            return (await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId).ToArray();
        }
        var positive = await Find(false,Day.AddDays(1));
        var negative = await Find(true,Day.AddDays(1));
        Assert.Equal([1],positive);
        Assert.Equal([2,3,4,5,6],negative);
        Assert.Empty(await Find(false,Day));
    }

    [Theory]
    [InlineData("alpha", false, "alpha printer", true)]
    [InlineData("alpha", false, "printer alpha", false)]
    [InlineData("alpha", true, "printer alpha", true)]
    [InlineData("alpha beta", true, "alpha other beta", false)]
    [InlineData("alpha beta", true, "alpha beta", true)]
    [InlineData("box@example.test", false, "box@example.test", false)]
    [InlineData("box@example.test", false, "box example test", true)]
    public async Task DestinationUsesSpreadOutWhereOverrideRatherThanGenericWordPrefix(string value,bool contains,string destination,bool match)
    {
        var store=new SimulatedFoundSearchStore([new(1,"test","type","",null)],distributionEvents:[new(1,1,ImageDistributionChannel.Print,1,Day,destination)]);
        var receipt=await store.SearchCriteriaAsync(new([new ImageDistributionCriterion(ImageDistributionChannel.Print,false,destination:value,containsText:contains)],FoundSearchMode.Replace),default);
        Assert.Equal(match?1:0,receipt!.Count);
    }

    [Fact]
    public async Task BrokenDistributionFilterRequiresConfirmationToOmitTheWholeGroup()
    {
        await using var controller=new FoundSearchController(new(Store(),NullLogger<FoundSearchService>.Instance),Analyzer());
        await controller.SearchAsync("6",FoundSearchMode.Replace);
        await controller.SearchXmlAsync("<Options><Option name='Image.SpreadOutHow' value='8'/><Option name='Image.SpreadOutWho' value='bad'/><Option name='КодДокумента' value='1'/></Options>",FoundSearchMode.Replace);
        Assert.True(controller.CanConfirmXml); Assert.Equal(6,Assert.Single(controller.Items).DocumentId);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(1,Assert.Single(controller.Items).DocumentId);
    }
}
