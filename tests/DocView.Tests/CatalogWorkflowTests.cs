using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class CatalogWorkflowTests
{
    internal static CatalogBrowser Browser(SimulatedCatalogStore store)=>new(store,store,store,store,NullLogger<CatalogBrowser>.Instance);
    internal static SimulatedCatalogDocument Doc(int id,int type=10,int[]? people=null,byte protection=0,DateTime? date=null,DateTime[]? archived=null)=>
        new(new(id,type,"Тип "+type,"Документ "+id,"№"+id,date??new DateTime(2026,10,1),"Описание",false,null,""),people??[1,2],archived??[new(2026,10,1)],protection);
    internal static IReadOnlyDictionary<LookupKind,IReadOnlyList<LookupEntry>> Lookups()=>new Dictionary<LookupKind,IReadOnlyList<LookupEntry>>
    {
        [LookupKind.CurrentOrganization]=[new(0,"Все организации"),new(1,"Наша организация"),new(4,"Другая организация")],
        [LookupKind.Person]=[new(1,"Наша организация"),new(2,"Контрагент"),new(3,"Физическое лицо"),new(4,"Другая организация")],
        [LookupKind.Employee]=[new(2,"Получатель"),new(3,"Получатель 2")]
    };
    internal static SimulatedCatalogStore Store(CatalogPreferences? prefs=null,string pins="",IReadOnlyList<SimulatedCatalogDocument>? docs=null)=>
        new(docs??[Doc(101),Doc(102,11),Doc(103,people:[1]),Doc(104,people:[1,3]),Doc(105,people:[4,2])],
            [new(10,null,"Тип 10"),new(11,10,"Тип 11"),new(12,null,"Пустой тип")],Lookups(),prefs??new(1),new HashSet<int>{3},pinnedDocuments:pins);

    [Fact]
    public async Task Read_does_not_initialize_settings_or_choose_an_organization()
    {
        using var store=new SimulatedCatalogStore([],[],Lookups());var browser=Browser(store);
        Assert.Null((await browser.SessionAsync(default))!.Preferences);
        Assert.Null(await browser.PinnedAsync(default));
        await browser.LookupAsync(LookupKind.CurrentOrganization,"",new(),default);
        Assert.Null((await browser.SessionAsync(default))!.Preferences);
        Assert.Equal(CatalogWriteOutcome.OrganizationDenied,(await browser.SavePreferencesAsync(new(999),null,default)).Outcome);
        Assert.Null((await browser.SessionAsync(default))!.Preferences);
        Assert.Equal(CatalogWriteOutcome.Completed,(await browser.SavePreferencesAsync(new(1),null,default)).Outcome);
        Assert.Equal("",(await browser.PinnedAsync(default))!.Original);
    }

    [Fact]
    public async Task Current_organization_operator_and_counterparty_are_independent()
    {
        using var store=Store();var browser=Browser(store);var prefs=(await browser.SessionAsync(default))!.Preferences!;
        var children=await browser.ChildrenAsync(CatalogPath.Root,prefs,new(),default);
        Assert.Equal(1,(await browser.SessionAsync(default))!.EmployeeId);
        Assert.Equal(new[]{CatalogNodeKind.Organization,CatalogNodeKind.Person,CatalogNodeKind.Internal},children.Items.OrderBy(x=>x.Path.PersonId==0?99:x.Path.PersonId).Select(x=>x.Kind));
        Assert.Contains(children.Items,x=>x.Path.PersonId==0&&x.Kind==CatalogNodeKind.Internal);
        Assert.DoesNotContain(children.Items,x=>x.Path.PersonId==1);
        var page=await browser.DocumentsAsync(CatalogPath.Parse("|\\L:2\\T:10"),prefs,new(),default);
        Assert.Equal(new[]{101},page.Items.Select(x=>x.DocumentId));
        Assert.Null(await browser.DetailsAsync(105,CatalogPath.Parse("|\\L:2\\T:10"),prefs,default));
    }

    [Fact]
    public async Task All_organizations_has_explicit_no_person_node_and_requires_explicit_save()
    {
        using var store=Store(docs:[Doc(101),Doc(102,people:[])]);var browser=Browser(store);
        var prefs=new CatalogPreferences(null,CatalogGrouping.Person);
        Assert.Equal(CatalogWriteOutcome.Completed,(await browser.SavePreferencesAsync(prefs,new(1),default)).Outcome);
        var nodes=await browser.ChildrenAsync(CatalogPath.Root,prefs,new(),default);
        Assert.Contains(nodes.Items,x=>x.Kind==CatalogNodeKind.NoPerson&&x.Path.PersonId==0);
        var docs=await browser.DocumentsAsync(CatalogPath.Parse("|\\L:0"),prefs,new(),default);
        Assert.Equal(new[]{102},docs.Items.Select(x=>x.DocumentId));
    }

    [Theory]
    [InlineData(false,1)]
    [InlineData(true,2)]
    public async Task Type_sublevels_include_descendants_only_when_requested(bool sublevels,int count)
    {
        var prefs=new CatalogPreferences(1,includeSublevels:sublevels);using var store=Store(prefs);var browser=Browser(store);
        var page=await browser.DocumentsAsync(CatalogPath.Parse("|\\L:2\\T:10"),prefs,new(),default);
        Assert.Equal(count,page.Items.Count);
        var children=await browser.ChildrenAsync(CatalogPath.Parse("|\\L:2\\T:10"),prefs,new(),default);
        Assert.Equal("|\\L:2\\T:11",Assert.Single(children.Items).Path.Value);
        Assert.Empty((await browser.DocumentsAsync(CatalogPath.Parse("|\\L:2\\T:12"),prefs,new(),default)).Items);
    }

    [Fact]
    public async Task Resolve_preserves_preferred_person_and_filters_and_returns_actual_type_route()
    {
        using var store=Store(docs:[Doc(101,11,[1,2,3]),Doc(102,people:[4,2])]);var browser=Browser(store);var prefs=new CatalogPreferences(1);
        var result=await browser.ResolveAsync(101,CatalogPath.Parse("|\\L:3"),prefs,default);
        Assert.Equal("|\\L:3\\T:11",result.Path!.Value);
        Assert.Equal(new[]{"|","|\\L:3","|\\L:3\\T:10","|\\L:3\\T:11"},result.Route!.Select(x=>x.Value));
        Assert.Null((await browser.ResolveAsync(102,CatalogPath.Root,prefs,default)).Path);
        Assert.Equal(prefs,(await browser.SessionAsync(default))!.Preferences);
    }

    [Fact]
    public async Task Documents_use_bounded_pages_and_stable_lookahead()
    {
        var prefs=new CatalogPreferences(1,CatalogGrouping.None);using var store=Store(prefs,docs:Enumerable.Range(1,205).Select(x=>Doc(x)).ToArray());var browser=Browser(store);
        var first=await browser.DocumentsAsync(CatalogPath.Root,prefs,new(),default);
        var second=await browser.DocumentsAsync(CatalogPath.Root,prefs,new(100),default);
        var last=await browser.DocumentsAsync(CatalogPath.Root,prefs,new(200),default);
        Assert.Equal(100,first.Items.Count);Assert.True(first.HasMore);Assert.Equal(101,second.Items[0].DocumentId);
        Assert.True(second.HasMore);Assert.Equal(5,last.Items.Count);Assert.False(last.HasMore);
    }

    [Theory]
    [InlineData(1,"2026-10-01")]
    [InlineData(2,"2026-07-01")]
    [InlineData(3,"2026-10-01")]
    [InlineData(4,"2026-09-01")]
    [InlineData(5,"2026-01-01")]
    [InlineData(6,"2025-01-01")]
    public async Task Date_codes_apply_calendar_boundaries_without_changing_source_dates(int filter,string boundary)
    {
        var from=DateTime.ParseExact(boundary,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var prefs=new CatalogPreferences(1,CatalogGrouping.None,documentDateFilter:filter,archiveDateFilter:filter);
        using var store=new SimulatedCatalogStore([Doc(1,date:from,archived:[from]),Doc(2,date:from.AddTicks(-1),archived:[from]),Doc(3,date:from,archived:[from.AddTicks(-1)])],[],Lookups(),prefs,time:new FixedTime());
        Assert.Equal(new[]{1},(await Browser(store).DocumentsAsync(CatalogPath.Root,prefs,new(),default)).Items.Select(x=>x.DocumentId));
    }

    [Fact]
    public async Task Preferences_are_compare_and_swap_and_cancelled_write_publishes_nothing()
    {
        using var store=Store();var browser=Browser(store);var old=new CatalogPreferences(1);var next=new CatalogPreferences(4,CatalogGrouping.Type);
        Assert.Equal(CatalogWriteOutcome.ContextChanged,(await browser.SavePreferencesAsync(next,new(1,CatalogGrouping.Person),default)).Outcome);
        using var cts=new CancellationTokenSource();store.BeforeCommit=_=>{cts.Cancel();return Task.CompletedTask;};
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>browser.SavePreferencesAsync(next,old,cts.Token));
        Assert.Equal(old,(await browser.SessionAsync(default))!.Preferences);
        store.BeforeCommit=null;Assert.Equal(CatalogWriteOutcome.Completed,(await browser.SavePreferencesAsync(next,old,default)).Outcome);
        Assert.Equal(CatalogWriteOutcome.ContextChanged,(await browser.SavePreferencesAsync(old,old,default)).Outcome);
    }

    [Fact]
    public async Task Sharing_is_atomic_skips_protected_and_existing_rights_and_is_idempotent()
    {
        var prefs=new CatalogPreferences(1);using var store=new SimulatedCatalogStore([Doc(1),Doc(2),Doc(3,protection:1),Doc(4)],
            [new(10,null,"Тип")],Lookups(),prefs){ExistingRights=[(4,2,(byte)2)]};var browser=Browser(store);
        var request=new CatalogShareRequest(CatalogPath.Parse("|\\L:2\\T:10"),prefs,2);
        store.BeforeCommit=_=>throw new IOException("synthetic before-commit failure");
        await Assert.ThrowsAsync<IOException>(()=>browser.ShareAsync(request,default));Assert.Empty(store.Grants);
        store.BeforeCommit=null;Assert.Equal(2,(await browser.ShareAsync(request,default)).ChangedCount);
        Assert.Equal(new[]{1,2},store.Grants.OrderBy(x=>x.DocumentId).Select(x=>x.DocumentId));
        Assert.Equal(0,(await browser.ShareAsync(request,default)).ChangedCount);
        Assert.Equal(CatalogWriteOutcome.RecipientMissing,(await browser.ShareAsync(request with{RecipientId=999},default)).Outcome);
        Assert.Equal(CatalogWriteOutcome.ContextChanged,(await browser.ShareAsync(request with{Preferences=new(4)},default)).Outcome);
        Assert.Equal(2,store.Grants.Count);
    }

    [Fact]
    public async Task Pin_edit_keeps_unavailable_ids_and_rejects_inaccessible_additions_or_stale_snapshot()
    {
        using var store=Store(pins:"999,101");var browser=Browser(store);var pins=(await browser.PinnedAsync(default))!;
        Assert.Equal(new[]{101},(await browser.PinnedRowsAsync(pins,default)).Select(x=>x.DocumentId));
        Assert.Equal(CatalogWriteOutcome.PathMissing,(await browser.SavePinnedAsync(pins.With(777,true),pins,default)).Outcome);
        Assert.Equal("999,101",(await browser.PinnedAsync(default))!.Original);
        Assert.Equal(CatalogWriteOutcome.Completed,(await browser.SavePinnedAsync(pins.With(102,true),pins,default)).Outcome);
        Assert.Equal("999,101,102",(await browser.PinnedAsync(default))!.Original);
        Assert.Equal(CatalogWriteOutcome.ContextChanged,(await browser.SavePinnedAsync(pins.With(103,true),pins,default)).Outcome);
    }

    [Fact]
    public async Task Pinned_cycle_navigation_is_direct_and_independent_of_catalog_filters()
    {
        using var store=new SimulatedCatalogStore([Doc(1,people:[4]),Doc(2),Doc(3),Doc(4)],[],Lookups(),new(1),pinnedDocuments:"1")
            {Links=[(1,2),(2,3),(3,1)]};var browser=Browser(store);
        Assert.Equal(new[]{2,3},(await browser.LinkedAsync(1,CatalogLinkDirection.Both,new(),default)).Items.Select(x=>x.DocumentId));
        Assert.NotNull(await browser.NodeDetailsAsync(new(1),2,default));Assert.Null(await browser.NodeDetailsAsync(new(1),4,default));
        Assert.Null(await browser.NodeDetailsAsync(new(1,CatalogLinkDirection.Bases),2,default));
        Assert.NotNull(await browser.NodeDetailsAsync(new(1,CatalogLinkDirection.Results),2,default));
        Assert.Null(await browser.DetailsAsync(1,CatalogPath.Parse("|\\L:0\\T:10"),new(1),default));
    }

    private sealed class FixedTime:TimeProvider
    {public override DateTimeOffset GetUtcNow()=>new(2026,10,15,12,0,0,TimeSpan.Zero);}
}
