using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Restored incoming-fax semantics are independent of outgoing success filtering.</summary>
public sealed class IncomingFaxSearchTests
{
    [Theory]
    [InlineData(ImageDistributionChannel.Fax, false, true, true)]
    [InlineData(ImageDistributionChannel.Fax, false, false, true)]
    [InlineData(ImageDistributionChannel.Fax, true, true, false)]
    [InlineData(ImageDistributionChannel.Fax, true, false, false)]
    [InlineData(ImageDistributionChannel.Email, false, true, false)]
    public async Task XmlMatchesOnlyIncomingFaxRegardlessOfStatus(ImageDistributionChannel channel, bool outgoing, bool successful, bool expected)
    {
        const string xml="<Options><Option name=\"Image.Получено\"/></Options>";
        var analysis=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze(xml,DateTime.Today);
        Assert.IsType<IncomingFaxCriterion>(Assert.Single(analysis.Criteria));
        Assert.Null(Assert.Single(analysis.Review).Problem);
        var store=new SimulatedFoundSearchStore([new(1,"document","type","number",null),new(2,"no events","type","number",null)],
            distributionEvents:[new(1,11,channel,null,null,"",successful,outgoing)]);
        var receipt=await store.SearchCriteriaAsync(new(analysis.Criteria,FoundSearchMode.Replace),default);
        Assert.Equal(expected?1:0,receipt!.Count);
        Assert.Equal(expected?new[]{1}:[],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
