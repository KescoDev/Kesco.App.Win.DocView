using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Message, audit and financial decisions using deliberately split rows to catch accidental cross-row matches.</summary>
public sealed class ExtendedWorkflowSearchTests
{
    private static IReadOnlyList<DocumentCriterion> Parse(string options) => ExtendedSignatureSearchTests.Parse(options);
    private static FoundDocument[] Documents() => Enumerable.Range(1,3).Select(id=>new FoundDocument(id,"fixture","type","",null)).ToArray();
    private static async Task<int[]> Find(SimulatedFoundSearchStore store,string xml)
    {
        await store.SearchCriteriaAsync(new(Parse(xml),FoundSearchMode.Replace),default);
        return (await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId).ToArray();
    }
    [Fact]
    public async Task BothMessageParticipantsTextDateAndReadStateMustMatchTheSameVisibleMessage()
    {
        var store=new SimulatedFoundSearchStore(Documents(),messages:
        [new(1,2,1,new(2026,10,1),null,"prefix [x]% _~",IncomingVisible:true),
         new(1,3,2,new(2026,10,2),new(2026,10,2),"other",IncomingVisible:true),
         new(2,2,2,new(2026,10,1),new(2026,10,1),"prefix xAA",IncomingVisible:true,OutgoingVisible:true),
         new(3,2,2,new(2026,10,1),null,"prefix [x]% _~",GeneralVisible:false)]);
        Assert.Equal(new[]{2},await Find(store,"<Option name='Message.FromTo.Employees' value='2' value2='2'/>"));
        Assert.Equal(new[]{1},await Find(store,"<Option name='Message.Incoming.Text' value='[x]%' mode='intext'/>"));
        Assert.Empty(await Find(store,"<Option name='Message.Incoming.Text' value='[x]%'/>"));
        Assert.Equal(new[]{1},await Find(store,"<Option name='Message.Incoming.By' value='2'/><Option name='Message.Incoming.Unread'/><Option name='Message.Incoming.Date' min='01.10.2026' max='01.10.2026'/>"));
        Assert.Empty(await Find(store,"<Option name='Message.Incoming.Read'/><Option name='Message.Incoming.Unread'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='Message.Outgoing.By' value='2'/>"));
        var invalid=new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options><Option name='Message.Incoming.By' value='2'/><Option name='Message.Incoming.Date' min='broken'/><Option name='КодДокумента' value='1'/></Options>",new(2026,10,1));
        Assert.IsType<DocumentIdsCriterion>(Assert.Single(invalid.Criteria)); Assert.Contains(invalid.Review,x=>x.Name=="Message.Incoming" && x.Problem is not null);
    }
    [Fact]
    public async Task ImageAuditAndMetadataFiltersCannotCombineDifferentImages()
    {
        var store=new SimulatedFoundSearchStore(Documents(),imageMetadata:new Dictionary<int,IReadOnlyList<SimulatedImageMetadata>>
        {
            [1]=[new(1,100,10,StoredImageFormatSelection.Pdf,1,2,3,new(2026,10,1),new(2026,10,2),new(2026,10,2)),
                 new(1,200,20,StoredImageFormatSelection.Tiff,2,1,2,new(2026,10,2),new(2026,10,1),new(2026,10,1))],
            [2]=[new(2,100,10,StoredImageFormatSelection.Pdf,1,1,1,new(2026,10,1),new(2026,10,1),new(2026,10,1))], [3]=[]
        });
        Assert.Equal(new[]{2},await Find(store,"<Option name='Image.Сохранил' value='1'/><Option name='Image.ChangedBy' value='1'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='Image.Сохранил' value='1'/><Option name='Image.ДатаИзменения' min='01.10.2026' max='01.10.2026'/>"));
        Assert.Equal(new[]{1,2},await Find(store,"<Option name='Image.Сохранил' value='1' mode='and'/><Option name='Image.КоличествоСтраниц' min='10' max='10'/>"));
        Assert.Equal(new[]{1},await Find(store,"<Option name='Image.ИзменилХранилище' value='3'/><Option name='Image.ДатаАрхивирования' min='01.10.2026'/>"));
        Assert.Equal(new[]{1,2},await Find(store,"<Option name='Image.ИзменилХранилище'/>"));
        Assert.Empty(await Find(store,"<Option name='Image.Сохранил' value='999'/>"));
    }
    [Fact]
    public async Task NativeAmountsDeclaredPaymentDatesCuratorsAndIndependentFinancialOperationsKeepTheirOwnRules()
    {
        var store=new SimulatedFoundSearchStore(Documents(),formFinancialFacts:new Dictionary<int,SimulatedFormFinancialFacts>
        {
            [1]=new(1,forms:[new(1,true,10,true,new(2026,10,1))],contractCurators:[null],operations:
                [new(1,new(2026,10,2),true,false),new(2,new(2026,10,1),false,true)]),
            [2]=new(2,false,forms:[new(2,false,20,false,new(2026,10,1))],contractCurators:[0,2],accountingDocument:true,postingAccountingIds:[3],operations:[new(1,new(2026,10,1),true,true)]),
            [3]=new(3)
        });
        Assert.Equal(new[]{1},await Find(store,"<Option name='СуммаДокумента' min='10' max='10'/>"));
        Assert.Equal(new[]{1},await Find(store,"<Option name='EForm.ДатаОплаты' min='01.10.2026'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='EForm.LinkedToByCurator'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='EForm.LinkedToByCurator' value='2'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='Бухгалтерский'/><Option name='1C.Проведен' value='3'/>"));
        Assert.Equal(new[]{1,3},await Find(store,"<Option name='1C.НеПроведен' value='3'/>"));
        Assert.Equal(new[]{2},await Find(store,"<Option name='EForm.ChangedBy' value='2'/>"));
        Assert.Empty(await Find(store,"<Option name='EForm.ChangedByMe' value='2'/>"));
        // Legacy stores independent financial conditions, so type/date may belong to different transactions.
        Assert.Equal(new[]{1,2},await Find(store,"<Option name='Transaction.ТипФиноперации' value='1'/><Option name='Transaction.ДатаФиноперации' min='01.10.2026' max='01.10.2026'/>"));
        Assert.Equal(new[]{3},await Find(store,"<Option name='Transaction.Hasnot'/>"));
    }
    [Fact]
    public async Task LinkCyclesTerminateAndMissingExpandedTypesNeverBroadenAnExistingSelection()
    {
        var store=new SimulatedFoundSearchStore(Documents(),links:[new(1,2),new(2,3),new(3,1)],
            typeCatalog:[new(1,null),new(2,1),new(3,null)],documentTypes:new Dictionary<int,int>{[1]=1,[2]=2,[3]=3});
        Assert.Equal(new[]{3},await Find(store,"<Option name='СвязанСДокументом' ID='1' Osnovaniya='true' Vytekayuschie='false'/>"));
        Assert.Equal(new[]{1,2,3},await Find(store,"<Option name='СвязанСДокументом' ID='1' Osnovaniya='true' OsnovaniyaAll='true' Vytekayuschie='false'/>"));
        Assert.Equal(new[]{2,3},await Find(store,"<Option name='ТипОснования' value='1,1C'/>"));
        Assert.Empty(await Find(store,"<Option name='ТипОснования' value='999C'/>"));
        Assert.Equal(new[]{1,2,3},await Find(store,"<Option name='НетТипаОснования' value='999C'/>"));
    }
}
