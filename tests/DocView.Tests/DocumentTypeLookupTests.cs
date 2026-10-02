using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Source type-picker directory and detached selected-list contracts, independent of WPF and document population.</summary>
public sealed class DocumentTypeLookupTests
{
    private static SimulatedCatalogStore Store() => new([],
        [new(1,null,"01 Parent"),new(11,1,"02 Child"),new(12,11,"03 Grandchild"),new(20,null,"Synonym group",true),
         new(21,20,"04 Similar A"),new(22,20,"05 Similar B"),new(23,21,"06 Detail"),new(30,null,"_%[x]~ O'Brien"),new(40,30,"Invisible group",true)],
        new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new(999));
    private static CatalogBrowser Browser(SimulatedCatalogStore store, ILookupReader? lookups = null, TimeSpan? timeout = null) =>
        new(store, lookups ?? store, store, store, NullLogger<CatalogBrowser>.Instance, timeout);

    [Fact]
    public async Task Named_directory_is_independent_of_empty_documents_and_organization_and_preserves_literal_filter()
    {
        using var store = Store(); var browser = Browser(store);
        var all = await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(), default);
        Assert.Equal(7, all.Items.Count); Assert.DoesNotContain(all.Items, x => x.Id == 20);
        Assert.Equal(30, Assert.Single((await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "_%[x]~", new(), default)).Items).Id);
        Assert.Empty((await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "absent", new(), default)).Items);
    }
    [Fact]
    public async Task Related_lists_use_immediate_children_and_only_unnamed_parent_siblings()
    {
        using var store = Store(); var browser = Browser(store);
        Assert.Equal(11, Assert.Single((await browser.TypeLookupAsync(DocumentTypeLookupSection.Children, 1, "", new(), default)).Items).Id);
        Assert.Empty((await browser.TypeLookupAsync(DocumentTypeLookupSection.Similar, 11, "", new(), default)).Items);
        Assert.Equal(22, Assert.Single((await browser.TypeLookupAsync(DocumentTypeLookupSection.Similar, 21, "", new(), default)).Items).Id);
        Assert.Empty((await browser.TypeLookupAsync(DocumentTypeLookupSection.Similar, 999, "", new(), default)).Items);
    }
    [Fact]
    public async Task Main_selection_defaults_descendants_related_click_keeps_parent_and_double_click_focuses_related_type()
    {
        using var store = Store(); await using var controller = new DocumentTypePickerViewModel(Browser(store));
        await controller.SearchAsync(""); Assert.Null(controller.Selection); Assert.False(controller.CanApply);
        await controller.SelectAsync(controller.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All);
        Assert.True(controller.IncludeDescendants); Assert.True(controller.CanApply);
        var child = Assert.Single(controller.Children.Items); await controller.SelectAsync(child, DocumentTypeLookupSection.Children);
        Assert.Equal(11, controller.BuildChoice().Entry.Id); Assert.Equal(1, controller.ParentId); Assert.True(controller.BuildChoice().Descendants);
        await controller.FocusTypeAsync(child, DocumentTypeLookupSection.Children);
        Assert.Equal(11, controller.ParentId); Assert.Equal(12, Assert.Single(controller.Children.Items).Id);
        controller.IncludeSimilar = true;
        await controller.SelectAsync(controller.Items.Single(x => x.Id == 12), DocumentTypeLookupSection.All);
        Assert.False(controller.IncludeDescendants); Assert.True(controller.IncludeSimilar);
    }
    [Fact]
    public async Task New_filter_invalidates_old_rows_related_choices_and_pending_apply()
    {
        using var store = Store(); await using var controller = new DocumentTypePickerViewModel(Browser(store)); await controller.SearchAsync("");
        var previous = controller.Items.Single(x => x.Id == 1); await controller.SelectAsync(previous, DocumentTypeLookupSection.All);
        var oldChild = Assert.Single(controller.Children.Items); await controller.SearchAsync("Similar");
        Assert.Null(controller.Selection); Assert.Empty(controller.Children.Items); Assert.False(controller.CanApply);
        await Assert.ThrowsAsync<ArgumentException>(() => controller.SelectAsync(previous, DocumentTypeLookupSection.All));
        await Assert.ThrowsAsync<ArgumentException>(() => controller.SelectAsync(oldChild, DocumentTypeLookupSection.Children));
        Assert.Throws<InvalidOperationException>(controller.BuildChoice);
    }
    [Fact]
    public async Task Removing_one_id_or_flag_selection_never_edits_neighbor_ids_or_broader_variants()
    {
        using var store = Store(); await using var draft = new LookupViewModel(Browser(store), LookupKind.DocumentType, "1,11,21,1C", LookupValueFormat.Types);
        draft.Remove(draft.Selected.Single(x => x.Id == 1 && !x.Descendants)); Assert.Equal("11,21,1C", draft.BuildValue());
        draft.AddType(new(new(1, "01 Parent"), false, false)); Assert.Equal("11,21,1C,1", draft.BuildValue());
        draft.AddType(new(new(1, "01 Parent"), true, false)); Assert.Equal("11,21,1C,1", draft.BuildValue());
        draft.Remove(draft.Selected.Single(x => x.Id == 11)); Assert.Equal("21,1C,1", draft.BuildValue());
    }
    [Fact]
    public async Task Exact_no_op_and_name_resolution_preserve_original_spelling_missing_ids_and_invalid_tokens()
    {
        using var store = Store(); await using var draft = new LookupViewModel(Browser(store), LookupKind.DocumentType, " +1C,999C,bad", LookupValueFormat.Types);
        await draft.ResolveTypeNamesAsync(draft.Selected);
        Assert.Equal("01 Parent", draft.Selected[0].Caption); Assert.True(draft.Selected[0].Observed); Assert.False(draft.Selected[1].Observed);
        draft.AddType(new(new(1, "01 Parent"), true, false)); Assert.Equal(" +1C,999C,bad", draft.BuildValue());
        draft.AddType(new(new(11, "02 Child"), false, false)); Assert.Throws<ArgumentException>(draft.BuildValue);
        draft.Remove(draft.Selected.Single(x => x.Id is null)); Assert.Equal("1C,999C,11", draft.BuildValue());
    }
    [Fact]
    public async Task Paging_is_bounded_and_focus_locates_without_materializing_all_names()
    {
        using var store = new SimulatedCatalogStore([], Enumerable.Range(1, 205).Select(i => new SimulatedCatalogType(i, null, $"Type {i:000}")).ToArray(),
            new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>()); var browser = Browser(store);
        var first = await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(), default); Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore);
        Assert.Equal(200, await browser.LocateTypeLookupAsync(205, default)); Assert.Null(await browser.LocateTypeLookupAsync(999, default));
        await using var controller = new DocumentTypePickerViewModel(browser); await controller.SearchAsync(""); await controller.PageAsync(1); Assert.Equal(100, controller.Offset);
        await controller.PageAsync(1); Assert.Equal(5, controller.Items.Count); Assert.False(controller.HasMore);
        Assert.Empty((await browser.TypeNamesAsync([999], default))); await Assert.ThrowsAsync<ArgumentException>(() => browser.TypeNamesAsync(Enumerable.Range(1, 101).ToArray(), default));
    }
    [Fact]
    public async Task Late_uncancellable_related_read_cannot_overwrite_new_parent_or_its_default_flags()
    {
        using var store = Store(); var probe = new Probe(store) { BlockParent = 1 }; await using var controller = new DocumentTypePickerViewModel(Browser(store, probe)); await controller.SearchAsync("");
        var old = controller.SelectAsync(controller.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All); await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var newer = controller.SelectAsync(controller.Items.Single(x => x.Id == 21), DocumentTypeLookupSection.All); probe.Release.TrySetResult(); await Task.WhenAll(old, newer).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(21, controller.ParentId); Assert.Equal(23, Assert.Single(controller.Children.Items).Id); Assert.Equal(22, Assert.Single(controller.Similar.Items).Id); Assert.True(controller.CanApply);
    }
    [Fact]
    public async Task Deadline_or_second_section_failure_prevents_partial_related_apply_and_keeps_draft_detached()
    {
        using var store = Store(); var probe = new Probe(store) { FailSimilar = true }; await using var controller = new DocumentTypePickerViewModel(Browser(store, probe)); await controller.SearchAsync("");
        await controller.SelectAsync(controller.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All); Assert.False(controller.CanApply); Assert.Empty(controller.Children.Items); Assert.Contains("недоступен", controller.Status);
        probe.FailSimilar = false; probe.WaitForCancellation = true;
        await using var timed = new DocumentTypePickerViewModel(Browser(store, probe, TimeSpan.FromMilliseconds(80))); await timed.SearchAsync("");
        await timed.SelectAsync(timed.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All); Assert.False(timed.CanApply); Assert.True(probe.Cancelled);
    }
    [Fact]
    public async Task Owned_disposal_cancels_related_read_and_drains_before_returning()
    {
        using var store = Store(); var probe = new Probe(store) { WaitForCancellation = true }; var controller = new DocumentTypePickerViewModel(Browser(store, probe)); await controller.SearchAsync("");
        var pending = controller.SelectAsync(controller.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All); await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await controller.DisposeAsync(); await pending; Assert.True(probe.Cancelled); Assert.False(controller.CanApply); Assert.False(controller.IsBusy);
    }
    [Theory]
    [InlineData(DocumentTypeLookupSection.All, 1)]
    [InlineData(DocumentTypeLookupSection.Children, null)]
    [InlineData(DocumentTypeLookupSection.Similar, 0)]
    public async Task Application_rejects_invalid_type_context_before_provider(DocumentTypeLookupSection section, int? parent)
    { using var store = Store(); await Assert.ThrowsAsync<ArgumentException>(() => Browser(store).TypeLookupAsync(section, parent, "", new(), default)); }

    [Fact]
    public async Task Rapid_accept_observes_pending_selection_before_building_the_choice()
    {
        using var store = Store(); var probe = new Probe(store) { BlockParent = 1 }; await using var controller = new DocumentTypePickerViewModel(Browser(store, probe)); await controller.SearchAsync("");
        var load = controller.SelectAsync(controller.Items.Single(x => x.Id == 1), DocumentTypeLookupSection.All); await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var accept = controller.AwaitSelectionAsync(); Assert.False(accept.IsCompleted); Assert.False(controller.CanApply);
        probe.Release.TrySetResult(); await Task.WhenAll(load, accept); Assert.Equal(1, controller.BuildChoice().Entry.Id); Assert.True(controller.BuildChoice().Descendants);
    }
    [Fact]
    public async Task Invisible_direct_child_group_still_defaults_descendant_flag_like_source_DataTable_count()
    {
        using var store = Store(); await using var controller = new DocumentTypePickerViewModel(Browser(store)); await controller.SearchAsync("");
        await controller.SelectAsync(controller.Items.Single(x => x.Id == 30), DocumentTypeLookupSection.All);
        Assert.Empty(controller.Children.Items); Assert.True(controller.IncludeDescendants); Assert.True(controller.CanApply);
    }
    [Fact]
    public async Task Explicit_similar_choice_retains_dynamic_flag_and_source_descendant_sentence()
    {
        using var store = Store(); await using var draft = new LookupViewModel(Browser(store), LookupKind.DocumentType, "", LookupValueFormat.Types);
        draft.AddType(new(new(21, "04 Similar A"), true, true)); Assert.Equal("21SC", draft.BuildValue());
        Assert.Equal("04 Similar A (c уточнениями) (включая похожие типы)", Assert.Single(draft.Selected).DisplayCaption);
    }
    [Fact]
    public async Task Demo_picker_choice_and_found_search_share_the_same_synonym_directory()
    {
        using var directory = CatalogDemo.Create(); await using var picker = new DocumentTypePickerViewModel(Browser(directory)); await picker.SearchAsync("");
        await picker.SelectAsync(picker.Items.Single(x => x.Id == 4), DocumentTypeLookupSection.All); picker.IncludeSimilar = true;
        Assert.Equal(5, Assert.Single(picker.Similar.Items).Id);
        await using var draft = new LookupViewModel(Browser(directory), LookupKind.DocumentType, "", LookupValueFormat.Types); draft.AddType(picker.BuildChoice());
        var found = new SimulatedFoundSearchStore([new(1005, "Synthetic sibling document", "Тестовый счёт", "5", null)],
            typeCatalog: CatalogDemo.SearchTypeFacts, documentTypes: new Dictionary<int, int> { { 1005, 5 } });
        await found.SearchCriteriaAsync(new([DocumentTypeSearchTests.Parse(draft.BuildValue())], FoundSearchMode.Replace), default);
        Assert.Equal(1005, Assert.Single((await found.ReadAsync(new(), default)).Items).DocumentId);
    }

    private sealed class Probe(SimulatedCatalogStore store) : ILookupReader, ITypeLookupReader
    {
        public int? BlockParent { get; init; }
        public bool FailSimilar { get; set; }
        public bool WaitForCancellation { get; set; }
        public bool Cancelled { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously); public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => store.ReadLookupAsync(kind, text, page, token);
        public async Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section, int? parent, string text, PageRequest page, CancellationToken token)
        {
            if (section == DocumentTypeLookupSection.Children && parent == BlockParent) { Started.TrySetResult(); await Release.Task; token = default; }
            if (section == DocumentTypeLookupSection.Children && WaitForCancellation) { Started.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); } catch (OperationCanceledException) { Cancelled = true; throw; } }
            if (section == DocumentTypeLookupSection.Similar && FailSimilar) throw new IOException("Fixture failure");
            return await store.ReadTypeLookupAsync(section, parent, text, page, token);
        }
        public Task<int?> LocateTypeLookupAsync(int id, CancellationToken token) => store.LocateTypeLookupAsync(id, token);
        public Task<bool> HasTypeChildrenAsync(int id, CancellationToken token) => store.HasTypeChildrenAsync(id, token);
        public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => store.ReadTypeNamesAsync(ids, token);
    }
}
