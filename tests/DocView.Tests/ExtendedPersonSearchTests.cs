using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Same-person correlation, theme/project hierarchy and missing-root behavior against an independent person fixture.</summary>
public sealed class ExtendedPersonSearchTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["value='1,2' mode='and'",new[]{1}];
        yield return ["PersonOrganization='true' PersonArea='10' PersonUsers='31;other'",new[]{3}];
        yield return ["PersonOrganization='false' PersonPhysical='true'",new[]{1,2,3}]; // Legacy flag means nonempty, including 'false'.
        yield return ["PersonBank='true'",new[]{3}];
        yield return ["PersonCheck='true'",new[]{1}];
        yield return ["PersonUncheck='true'",new[]{1,2}];
        yield return ["PersonBank='true' PersonCheck='true' PersonUncheck='true'",new[]{3}];
        yield return ["PersonArea='10' PersonOPForma='20'",new[]{1,3}];
        yield return ["PersonUsers='30;owner'",new[]{1}];
        yield return ["PersonThemes='1;root' PersonSubThemes='true'",new[]{1,3}];
        yield return ["PersonThemes='1;root'",Array.Empty<int>()];
        yield return ["PersonThemes='-1'",new[]{1,2}];
        yield return ["PersonThemes='999;missing' PersonSubThemes='true'",Array.Empty<int>()];
        yield return ["PersonAnyBusinessProject='true' PersonBusinessProject='999'",new[]{1,3}];
        yield return ["PersonNullBusinessProject='true'",new[]{1,2}];
        yield return ["PersonBusinessProject='2'",new[]{1}];
        yield return ["PersonBusinessProject='1' PersonSubBusinessProject='true'",new[]{1,3}];
        yield return ["PersonBusinessProject='999' PersonSubBusinessProject='true'",Array.Empty<int>()];
    }
    [Theory,MemberData(nameof(Cases))]
    public async Task FiltersBelongToOneAuthorizedLinkedPersonAndKeepLegacyAttributeFlags(string attributes,int[] expected)
    {
        var store=new SimulatedFoundSearchStore(Enumerable.Range(1,3).Select(id=>new FoundDocument(id,"fixture","type","",null)),
            personLinks:[(1,1),(1,2),(2,2),(3,3)], people:
            [new(1,1,false,true,10,[20],[30],[2],2),new(2,2,false,false,11,[21],[31],[],null),new(3,1,true,null,10,[20],[31],[3],3)],
            personThemes:[new(1,1,6),new(2,2,3),new(3,4,5)],businessProjects:[new(1,1,6),new(2,2,3),new(3,4,5)]);
        var parsed=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options><Option name='ЛицаКонтрагенты' "+attributes+"/></Options>",new(2026,10,1));
        Assert.All(parsed.Review,x=>Assert.Null(x.Problem));
        await store.SearchCriteriaAsync(new(parsed.Criteria,FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
