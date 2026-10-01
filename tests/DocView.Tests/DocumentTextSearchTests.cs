using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Audited XML text modes, literal fragments and approved character equivalence without UI/SQL dependencies.</summary>
public sealed class DocumentTextSearchTests
{
    internal static readonly FoundDocument[] Documents =
    [
        new(1,"ABC Договор_%[x]~ O'Brien","Тестовый акт","MO-1",null),
        new(2,"Префикс АВC конец","Тестовый счёт","X-AB",null),
        new(3,"","Тестовый договор","",null),
        new(4,"Договор поставки акт","Тестовый акт","XABX",null),
        new(5,"Договор акт","Тестовый счёт","AB-X",null),
        new(6,"Счёт ÄŽ","Тестовый договор","Q_%-1",null)
    ];

    internal static IEnumerable<(DocumentTextCriterion Criterion, int[] Expected)> Cases()
    {
        yield return (new(DocumentTextField.Title,"АВС"),[1,2]);
        yield return (new(DocumentTextField.Title,"ABC",DocumentTextPosition.Prefix),[1]);
        yield return (new(DocumentTextField.Title,"Договор акт"),[5]);
        yield return (new(DocumentTextField.Title,"_%[x]~"),[1]);
        yield return (new(DocumentTextField.Title,"O'Brien"),[1]);
        yield return (new(DocumentTextField.Title,"ÄŽ"),[6]);
        yield return (new(DocumentTextField.Title,"az"),[6]);
        yield return (new(DocumentTextField.Title,"Test contract"),[3]);
        yield return (new(DocumentTextField.Title,"Тестовый договор"),[3]);
        yield return (new(DocumentTextField.Title,""),[1,2,4,5,6]);
        yield return (new(DocumentTextField.Title," ABC"),[2]);
        yield return (new(DocumentTextField.Title,"  ABC"),[]);
        yield return (new(DocumentTextField.Title,"' OR 1=1 --"),[]);
        yield return (new(DocumentTextField.Number,"MÖ-1"),[1]);
        yield return (new(DocumentTextField.Number,"AB",DocumentTextPosition.PrefixOrSuffix),[2,5]);
        yield return (new(DocumentTextField.Number,"АВ"),[2,4,5]);
        yield return (new(DocumentTextField.Number,"AB",DocumentTextPosition.Prefix),[5]);
        yield return (new(DocumentTextField.Number,"_%"),[6]);
        yield return (new(DocumentTextField.Number,"_%-1",DocumentTextPosition.PrefixOrSuffix),[6]);
        yield return (new(DocumentTextField.Number,"",missingNumber:true),[3]);
        yield return (new(DocumentTextField.Number," AB"),[]);
        yield return (new(DocumentTextField.Title,new string('%',4000)),[]);
        yield return (new(DocumentTextField.Number,new string('_',4000),DocumentTextPosition.PrefixOrSuffix),[]);
    }

    [Fact]
    public async Task SimulatorHonorsTextRulesAndOriginalInput()
    {
        var store = new SimulatedFoundSearchStore(Documents, englishTypeNames: new Dictionary<int,string>{{3,"Test contract"},{6,"Test contract"}});
        foreach (var (criterion, expected) in Cases())
        {
            string original = criterion.Value;
            await store.SearchCriteriaAsync(new([criterion],FoundSearchMode.Replace),default);
            var page = await store.ReadAsync(new(),default);
            var actual = page.Items.Select(x=>x.DocumentId).ToArray();
            if (expected.Contains(3)) Assert.Equal("Тестовый договор",page.Items.Single(x=>x.DocumentId==3).Title);
            Assert.Equal(expected,actual); Assert.Equal(original,criterion.Value);
        }
    }

    [Theory]
    [InlineData("Название","abc","",DocumentTextPosition.Contains,false)]
    [InlineData("Название","abc","intext",DocumentTextPosition.Contains,false)]
    [InlineData("Название","","",DocumentTextPosition.Contains,false)]
    [InlineData("Номер","abc","",DocumentTextPosition.PrefixOrSuffix,false)]
    [InlineData("Номер","abc","intext",DocumentTextPosition.PrefixOrSuffix,false)]
    [InlineData("Номер","abc","no",DocumentTextPosition.PrefixOrSuffix,false)]
    [InlineData("Номер","","NO",DocumentTextPosition.PrefixOrSuffix,true)]
    public void XmlPreservesActualLegacyModes(string name,string value,string mode,DocumentTextPosition position,bool missing)
    {
        var result = new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze($"<Options><Option name='{name}' value='{value}' mode='{mode}'/></Options>",DateTime.Today);
        Assert.Null(Assert.Single(result.Review).Problem);
        var criterion = Assert.IsType<DocumentTextCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(value,criterion.Value); Assert.Equal(position,criterion.Position); Assert.Equal(missing,criterion.MissingNumber);
    }

    [Fact]
    public void EmptyNumberWithoutNoModeRequiresReviewAndDomainRejectsInvalidRequests()
    {
        var result = new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options><Option name='Номер'/><Option name='КодДокумента' value='1'/></Options>",DateTime.Today);
        Assert.NotNull(result.Review[0].Problem); Assert.IsType<DocumentIdsCriterion>(Assert.Single(result.Criteria));
        Assert.Throws<ArgumentException>(()=>new DocumentTextCriterion(DocumentTextField.Number,""));
        Assert.Throws<ArgumentException>(()=>new DocumentTextCriterion(DocumentTextField.Number,"x",missingNumber:true));
        Assert.Throws<ArgumentException>(()=>new DocumentTextCriterion(DocumentTextField.Title,"x",DocumentTextPosition.PrefixOrSuffix));
        Assert.Throws<ArgumentException>(()=>new DocumentTextCriterion(DocumentTextField.Title,new string('x',4001)));
    }

    [Fact]
    public void EquivalenceDoesNotNormalizeWhitespacePunctuationOrUnrelatedLetters()
    {
        const string input=" АВÖ-_%[x]~\tЖ  ";
        Assert.Equal(" abo-_%[x]~\tЖ  ",DocumentSearchEquivalence.Normalize(input));
        Assert.Equal(" АВÖ-_%[x]~\tЖ  ",input);
    }
}
