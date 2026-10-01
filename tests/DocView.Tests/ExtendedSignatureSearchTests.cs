using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Independent signature-scope/author truth table, including damaged historical rows impossible to insert through current SQL triggers.</summary>
public sealed class ExtendedSignatureSearchTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["<Option name='Image.Sing.Подписан'/>", new[]{124,125}];
        yield return ["<Option name='Image.Sing.Подписан' value='1,2' mode='and'/>", new[]{124,125}];
        yield return ["<Option name='Image.Sing.Подписан' value='1,2,3' mode='and'/>", Array.Empty<int>()];
        yield return ["<Option name='EForm.Sing.Подписан'/>", new[]{123,125}];
        yield return ["<Option name='EForm.Sing.Подписан' Separate='False'/>", new[]{123,124,125}];
        yield return ["<Option name='EForm.NoSing.НеПодписан'/>", Array.Empty<int>()];
        yield return ["<Option name='EForm.NoSing.НеПодписан' value='2'/>", new[]{123,124}];
        yield return ["<Option name='Image.NoSing.НеИмеетШтампов' value='42'/>", new[]{123,125}];
        yield return ["<Option name='Image.Sing.ИмеетШтампы' value='42'/>", new[]{124}];
        yield return ["<Option name='Image.Sing.УстановленДСП' value='1'/>", new[]{123}];
        yield return ["<Option name='Image.Sing.УстановленДСП' value='3'/>", new[]{124}];
        yield return ["<Option name='Image.NoSign.НеДСП'/>", new[]{123,125}];
        yield return ["<Option name='Image.NoSing.НеАннулирован' Separate='False'/>", new[]{123,125}];
        yield return ["<Option name='Image.Sing.Аннулировано' value='1,2' mode='and'/>", new[]{124}];
        yield return ["<Option name='Image.Sing.Аннулировано' value='1,2,3' mode='and'/>", Array.Empty<int>()];
        yield return ["<Option name='Image.Sing.Аннулировано' Separate='False'/>", new[]{124,125}];
        yield return ["<Option name='Image.Sing.Аннулировано' value='1'/><Option name='Image.Sing.ДатаАннулирования' min='02.10.2026' max='02.10.2026'/>", Array.Empty<int>()];
        yield return ["<Option name='Image.Sing.Аннулировано' value='2'/><Option name='Image.Sing.ДатаАннулирования' min='01.10.2026' max='01.10.2026'/>", new[]{124}];
        yield return ["<Option name='EForm.Sing.Выполнен' value='2'/><Option name='EForm.Sing.ДатаВыполнения' min='01.10.2026'/>", new[]{125}];
        yield return ["<Option name='EForm.NoSing.НеВыполнен'/>", new[]{123,124}];
        yield return ["<Option name='Image.Sing.ДатаПодписания' min='02.10.2026' max='02.10.2026'/>", new[]{124,125}];
    }
    internal static SimulatedFoundSearchStore Store() => new(
        new[]{123,124,125}.Select(id=>new FoundDocument(id,"fixture","type","",null)),
        signatureFacts:new Dictionary<int,SimulatedSignatureSearchFacts>
        {
            [123]=new([new(101,null,1,1,new(2026,10,1))],[123],false,true),
            [124]=new([new(2,124,1,2,new(2026,10,1)),new(100,124,2,1,new(2026,10,2),42),new(101,124,3,1,new(2026,10,1))],[124],false,true),
            [125]=new([new(1,null,1,2,new(2026,10,1)),new(0,125,2,1,new(2026,10,2))],[125],true,true)
        });
    internal static IReadOnlyList<DocumentCriterion> Parse(string options)
    {
        var result = new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options>"+options+"</Options>", new(2026,10,1));
        Assert.All(result.Review,x=>Assert.Null(x.Problem)); return result.Criteria;
    }
    [Theory,MemberData(nameof(Cases))]
    public async Task AuthorScopeCompoundDatesAndNullImageStampSemanticsMatchExpectedDocuments(string options,int[] expected)
    {
        var store=Store(); await store.SearchCriteriaAsync(new(Parse(options),FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
