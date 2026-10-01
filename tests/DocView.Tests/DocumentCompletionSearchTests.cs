using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Completion search truth cases, employee quantifiers and XML validation independent of WPF/SQL.</summary>
public sealed class DocumentCompletionSearchTests
{
    internal static readonly DocumentCompletionSnapshot[] Snapshots =
    [
        new(true, [1], []), new(true, [2], []), new(true, [], [[]]),
        new(false, [], [[1], [2]]), new(false, [], [[1], [1]]), new(false, [], [[1], []]),
        new(false, [1], [[]]), new(false, [], []), new(false, [1], [])
    ];
    internal static IEnumerable<(DocumentCompletionCriterion Criterion, int[] Expected)> Cases()
    {
        yield return (new(true), [1,2,4,5,7,8,9]);
        yield return (new(false), [3,6,7]);
        yield return (new(true,[1]), [1,5,7,8,9]);
        yield return (new(true,[2]), [2,8,9]);
        yield return (new(true,[1,2]), [1,2,5,7,8,9]);
        yield return (new(true,[1,2],true), [8,9]);
        yield return (new(true,[2,1],true), [8,9]);
        yield return (new(true,[1,1],true), [1,5,7,8,9]);
        yield return (new(true,[int.MaxValue]), [8,9]);
    }
    [Fact]
    public async Task ApprovedGroupingAndIndependentIncompleteRulePreserveIntegrityDiagnostics()
    {
        var store = new SimulatedFoundSearchStore(Enumerable.Range(1,9).Select(i => new FoundDocument(i,"test","type","",null)),
            completionSnapshots: Snapshots.Select((s,i) => (s,i)).ToDictionary(x => x.i+1,x => x.s));
        foreach(var (criterion, expected) in Cases())
        {
            var receipt = await store.SearchCriteriaAsync(new([criterion], FoundSearchMode.Replace),default);
            var page = await store.ReadAsync(new(),default);
            Assert.Equal(expected,page.Items.Select(x => x.DocumentId));
            Assert.Equal(expected.Count(id => id is 8 or 9),receipt!.MissingContentCount);
            Assert.Equal(expected.Count(id => id is 7 or 9),receipt.SignatureWithoutFormCount);
        }
        await store.SearchCriteriaAsync(new([new DocumentCompletionCriterion(true),new DocumentCompletionCriterion(false)],FoundSearchMode.Replace),default);
        Assert.Equal(7,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
    }
    [Fact]
    public void SnapshotAndCriterionOwnTheirInputsAndEnforceCapacity()
    {
        int[] authors=[1], employees=[1,2]; IReadOnlyList<int>[] images=[authors];
        var state=new DocumentCompletionSnapshot(false,[],images); var criterion=new DocumentCompletionCriterion(true,employees,true);
        authors[0]=2; employees[0]=3; images[0]=[];
        Assert.True(state.Matches(new(true,[1]))); Assert.Equal([1,2],criterion.Employees);
        Assert.Throws<ArgumentException>(() => new DocumentCompletionCriterion(false,[1]));
        Assert.Throws<ArgumentException>(() => new DocumentCompletionCriterion(true,[0]));
        var large=new DocumentCompletionCriterion(true,Enumerable.Range(1,10000).ToArray());
        Assert.Throws<ArgumentException>(() => new FoundCriteriaSearch([large,new DocumentIdsCriterion([1])],FoundSearchMode.Replace));
    }
    [Theory]
    [InlineData("<Option name=\"Выполнен\" value=\"1,2\" mode=\"and\"/>",true,true,2)]
    [InlineData("<Option name=\"Выполнен\" value=\"1,2\" mode=\"or\"/>",true,false,2)]
    [InlineData("<Option name=\"Выполнен\"/>",true,false,0)]
    [InlineData("<Option name=\"НеВыполнен\"/>",false,false,0)]
    public void XmlRetainsPredicateAndWholeEmployeeQuantifier(string option,bool completed,bool every,int count)
    {
        var result=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options>"+option+"</Options>",new(2026,10,1));
        var criterion=Assert.IsType<DocumentCompletionCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(completed,criterion.Completed); Assert.Equal(every,criterion.EveryEmployee); Assert.Equal(count,criterion.Employees.Count);
    }
    [Theory]
    [InlineData("0")][InlineData("1,broken")][InlineData("1, 2")][InlineData("2147483648")]
    public void InvalidEmployeeMustBeReviewedRatherThanDropped(string value)
    {
        var result=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze($"<Options><Option name=\"Выполнен\" value=\"{value}\"/></Options>",new(2026,10,1));
        Assert.Empty(result.Criteria); Assert.NotNull(Assert.Single(result.Review).Problem);
    }
}
