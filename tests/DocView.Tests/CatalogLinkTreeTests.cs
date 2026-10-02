using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests;

public sealed class CatalogLinkTreeTests
{
    private static SimulatedCatalogStore Store() => new(
        [CatalogWorkflowTests.Doc(1), CatalogWorkflowTests.Doc(2, date: new(2026, 9, 1)), CatalogWorkflowTests.Doc(3, date: new(2026, 10, 1)), CatalogWorkflowTests.Doc(4, 11), CatalogWorkflowTests.Doc(5)],
        [new(10, null, "Тип 10"), new(11, 10, "Тип 11")], CatalogWorkflowTests.Lookups(), new(1, CatalogGrouping.None))
    {
        LinkFacts = [new(11, 2, 1, null, 4), new(12, 3, 1, null, 2), new(13, 4, 1, 8, 5), new(14, 5, 1, 8, 1), new(15, 1, 2), new(16, 900, 1, 9)],
        Fields = [new(8, 10, "Доступное поле", 1), new(9, 10, "Недоступное поле", 0)]
    };
    private static DocumentReadContext Context => new CatalogDocumentContext(CatalogPath.Root, new(1, CatalogGrouping.None));

    [Fact]
    public async Task Source_popup_groups_fields_then_unfield_leaves_and_never_leaks_empty_hidden_groups()
    {
        using var store = Store(); var browser = CatalogWorkflowTests.Browser(store);
        var page = await browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Bases, null, new(), new(), default);
        Assert.Equal(new[] { new DocumentLinkNodeKey(DocumentLinkNodeKind.Field, 8), new(DocumentLinkNodeKind.Document, 12), new(DocumentLinkNodeKind.Document, 11) }, page.Items.Select(x => x.Key));
        Assert.Equal("поле Доступное поле", page.Items[0].Caption);
        Assert.DoesNotContain(page.Items, x => x.Key.Id == 9);
        Assert.False(page.Items[1].HasChildren); Assert.Equal(3, page.Items[1].DocumentId);
        Assert.Equal("Документ 3", page.Items[1].Document!.Title);
        var field = await browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Bases, new(DocumentLinkNodeKind.Field, 8), new(sort: 2), new(), default);
        Assert.Equal(new[] { 14, 13 }, field.Items.Select(x => x.Key.Id));
    }

    [Theory]
    [InlineData(0, 12, 11)]
    [InlineData(1, 11, 12)]
    [InlineData(2, 12, 11)]
    public async Task Type_threshold_groups_only_unfield_links_and_applies_selected_sort(int sort, int first, int second)
    {
        using var store = Store(); var browser = CatalogWorkflowTests.Browser(store); var prefs = new DocumentLinkViewPreferences(2, sort);
        var page = await browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Bases, null, prefs, new(), default);
        Assert.Equal(new[] { DocumentLinkNodeKind.Field, DocumentLinkNodeKind.Type }, page.Items.Select(x => x.Key.Kind));
        var group = await browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Bases, new(DocumentLinkNodeKind.Type, 10), prefs, new(), default);
        Assert.Equal(new[] { first, second }, group.Items.Select(x => x.Key.Id));
    }

    [Fact]
    public async Task Direct_leaf_cannot_be_expanded_and_both_is_not_a_popup_direction()
    {
        using var store = Store(); var browser = CatalogWorkflowTests.Browser(store);
        await Assert.ThrowsAsync<ArgumentException>(() => browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Both, null, new(), new(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => browser.LinkTreeAsync(Context, 1, CatalogLinkDirection.Bases, new(DocumentLinkNodeKind.Document, 11), new(), new(), default));
    }

    [Fact]
    public async Task Changed_or_unauthorized_source_context_returns_no_names_or_capabilities()
    {
        using var store = Store(); var browser = CatalogWorkflowTests.Browser(store);
        var denied = new CatalogDocumentContext(CatalogPath.Root, new(4, CatalogGrouping.None));
        Assert.False(await browser.HasDirectLinksAsync(denied, 1, default));
        Assert.Empty((await browser.LinkTreeAsync(denied, 1, CatalogLinkDirection.Bases, null, new(), new(), default)).Items);
        Assert.False(await browser.HasDirectLinksAsync(new WorkDocumentContext(new(1, null)), 1, default));
        Assert.Empty((await browser.DocumentPeopleAsync(new DocumentNodeContext(900), 1, new(), default)).Items);
        Assert.Equal(new[] { 2, 1 }, (await browser.DocumentPeopleAsync(Context, 1, new(), default)).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Popup_reads_only_requested_group_and_cycle_leaves_are_finite()
    {
        using var store = Store(); await using var popup = new DocumentLinkPopupViewModel(CatalogWorkflowTests.Browser(store), Context, 1);
        await popup.LoadAsync(); Assert.True(popup.Initialized); Assert.False(popup.IsBusy); Assert.Equal(2, popup.Roots.Count);
        var bases = popup.Roots.Single(x => x.Direction == CatalogLinkDirection.Bases);
        var field = bases.Children.Single(x => x.Item?.Key.Kind == DocumentLinkNodeKind.Field);
        Assert.False(field.Loaded); Assert.True(Assert.Single(field.Children).IsPlaceholder);
        await popup.ExpandAsync(field); Assert.True(field.Loaded); Assert.Equal(2, field.Children.Count);
        var leaf = bases.Children.Single(x => x.Item?.Key.Id == 12);
        Assert.Empty(leaf.Children); await popup.ExpandAsync(leaf); Assert.Empty(leaf.Children);
        Assert.StartsWith("[3]", leaf.Caption);
    }

    [Fact]
    public async Task Group_paging_replaces_one_viewport_instead_of_accumulating_all_links()
    {
        using var store = new SimulatedCatalogStore(Enumerable.Range(1, 206).Select(x => CatalogWorkflowTests.Doc(x)).ToArray(),
            [new(10, null, "Тип 10")], CatalogWorkflowTests.Lookups(), new(1, CatalogGrouping.None))
        { LinkFacts = Enumerable.Range(2, 205).Select(x => new SimulatedDocumentLink(x, x, 1, 8, x)).ToArray(), Fields = [new(8, 10, "Поле")] };
        await using var popup = new DocumentLinkPopupViewModel(CatalogWorkflowTests.Browser(store), Context, 1);
        await popup.LoadAsync(); var field = Assert.Single(Assert.Single(popup.Roots).Children);
        await popup.ExpandAsync(field); Assert.Equal(100, field.Children.Count); Assert.True(field.HasMore);
        await popup.PageAsync(field, 100); Assert.Equal(100, field.Children.Count); Assert.Equal(100, field.Offset); Assert.Equal(102, field.Children[0].Item!.Key.Id);
        await popup.PageAsync(field, 200); Assert.Equal(5, field.Children.Count); Assert.False(field.HasMore);
        Assert.All(field.Children, x => Assert.Empty(x.Children));
    }
}
