using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class CatalogViewModelTests
{
    [Fact]
    public async Task Tree_is_lazy_and_resolve_restores_source_nested_route_without_initializing_other_branches()
    {
        using var store = CatalogWorkflowTests.Store(); await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        await controller.RefreshAsync(); var root = Assert.Single(controller.Roots);
        Assert.False(root.Loaded); Assert.True(Assert.Single(root.Children).IsPlaceholder); Assert.Empty(controller.Documents);
        await controller.GoToDocumentAsync(102);
        Assert.Equal("|\\L:2\\T:11", controller.Path.Value); Assert.Equal(102, controller.Details!.DocumentId);
        Assert.Equal(new[] { 102 }, controller.Documents.Select(x => x.DocumentId));
        var person = root.Children.Single(x => x.Item.Path.PersonId == 2); Assert.True(person.Loaded);
        Assert.False(root.Children.Single(x => x.Item.Path.PersonId == 3).Loaded);
        Assert.True(person.Children.Single(x => x.Item.Path.TypeId == 10).Loaded);
    }

    [Fact]
    public async Task Refresh_retains_page_card_and_explicit_context_and_rechecks_changed_settings()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.None); using var store = CatalogWorkflowTests.Store(prefs, docs: Enumerable.Range(1, 205).Select(x => CatalogWorkflowTests.Doc(x)).ToArray());
        await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store)); await controller.RefreshAsync();
        await controller.PageAsync(1); await controller.SelectDocumentAsync(120); await controller.RefreshCurrentAsync();
        Assert.Equal(100, controller.Offset); Assert.Equal(120, controller.Details!.DocumentId); Assert.Equal(new CatalogDocumentContext(CatalogPath.Root, prefs), controller.ReadContext);
        await store.SavePreferencesAsync(new(4, CatalogGrouping.Type), prefs, default); await controller.RefreshCurrentAsync();
        Assert.Equal(CatalogPath.Root, controller.Path); Assert.Equal(0, controller.Offset); Assert.Null(controller.Details); Assert.False(controller.CanGoBack);
        Assert.Equal("Архив Другая организация", Assert.Single(controller.Roots).Caption);
    }

    [Fact]
    public async Task Pin_warning_keeps_visible_roots_and_blocks_corrupt_csv_mutation()
    {
        using var store = CatalogWorkflowTests.Store(pins: "101,bad,999"); await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        await controller.RefreshAsync(); Assert.Equal(101, Assert.Single(controller.PinnedNodes).DocumentId); Assert.NotEmpty(controller.PinnedSettingsWarning); Assert.False(controller.CanChangePins);
        await controller.PinAsync(102, true); Assert.Equal("101,bad,999", (await store.ReadPinnedAsync(default))!.Original);
        await controller.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10")); Assert.NotEmpty(controller.Documents);
    }

    [Fact]
    public async Task Pin_root_and_direction_groups_use_typed_contexts_and_back_returns_to_catalog()
    {
        using var store = new SimulatedCatalogStore([CatalogWorkflowTests.Doc(1), CatalogWorkflowTests.Doc(2), CatalogWorkflowTests.Doc(3)], [], CatalogWorkflowTests.Lookups(), new(1, CatalogGrouping.None), pinnedDocuments: "1") { Links = [(1, 2), (3, 1), (2, 3)] };
        await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store)); await controller.RefreshAsync();
        var pin = Assert.Single(controller.PinnedNodes); await controller.ExpandPinnedAsync(pin); Assert.Equal(2, pin.Children.Count);
        await controller.SelectPinnedAsync(pin); Assert.Equal(new DocumentNodeContext(1), controller.ReadContext); Assert.Equal(new[] { 2, 3 }, controller.Documents.Select(x => x.DocumentId));
        await controller.SelectPinnedAsync(pin.Children.Single(x => x.Direction == CatalogLinkDirection.Results)); Assert.Equal(new[] { 2 }, controller.Documents.Select(x => x.DocumentId));
        await controller.SelectDocumentAsync(2); await controller.RefreshCurrentAsync();
        Assert.Same(pin, Assert.Single(controller.PinnedNodes)); Assert.True(pin.IsExpanded);
        Assert.True(pin.Children.Single(x => x.Direction == CatalogLinkDirection.Results).IsSelected);
        Assert.Equal(2, controller.Details!.DocumentId);
        await controller.BackAsync(); Assert.Equal(new DocumentNodeContext(1), controller.ReadContext);
        await controller.BackAsync(); Assert.IsType<CatalogDocumentContext>(controller.ReadContext);
        await controller.SelectPinnedAsync(pin); await controller.RefreshAsync();
        Assert.False(controller.IsDocumentNode); Assert.True(Assert.Single(controller.Roots).IsSelected);
        Assert.All(controller.PinnedNodes.SelectMany(x => x.Children.Prepend(x)), x => Assert.False(x.IsSelected));
    }

    [Fact]
    public async Task Detached_share_confirmation_is_invalidated_by_navigation_and_never_writes_the_new_folder()
    {
        using var store = CatalogWorkflowTests.Store(); await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store)); await controller.RefreshAsync();
        await controller.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10")); controller.RequestShare(2); Assert.True(controller.CanConfirmShare);
        var captured = new CatalogShareRequest(controller.Path, controller.Preferences!, 2);
        await controller.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:11")); controller.RequestCapturedShare(captured); Assert.False(controller.CanConfirmShare);
        await controller.ConfirmShareAsync(); Assert.Empty(store.Grants);
        controller.RequestShare(2); await controller.ConfirmShareAsync(); Assert.Equal(102, Assert.Single(store.Grants).DocumentId);
    }

    [Fact]
    public async Task Unknown_write_outcome_is_quarantined_until_authoritative_refresh()
    {
        using var store = CatalogWorkflowTests.Store(); await using var controller = new CatalogViewModel(CatalogWorkflowTests.Browser(store)); await controller.RefreshAsync();
        int writes = 0; store.BeforeCommit = _ => { writes++; throw new CatalogAccessException(Guid.NewGuid(), true); };
        await controller.SavePreferencesAsync(new(1, CatalogGrouping.Type)); Assert.True(controller.RequiresReconciliation);
        await controller.SavePreferencesAsync(new(1, CatalogGrouping.Type)); Assert.Equal(1, writes);
        store.BeforeCommit = null; await controller.RefreshCurrentAsync(); Assert.False(controller.RequiresReconciliation);
        await controller.SavePreferencesAsync(new(1, CatalogGrouping.Type)); Assert.Equal(CatalogGrouping.Type, controller.Preferences!.Grouping);
    }

    [Fact]
    public async Task Latest_read_replaces_pending_request_and_discards_late_uncancellable_completion()
    {
        using var store = CatalogWorkflowTests.Store(); var probe = new CatalogProbe(store); await using var controller = new CatalogViewModel(probe.Browser()); await controller.RefreshAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var requests = new List<string>();
        probe.Documents = async (path, prefs, page, token) => { requests.Add(path.Value); if (path.PersonId == 2) { entered.SetResult(); await release.Task; } return await store.ReadDocumentsAsync(path, prefs, page, default); };
        var first = controller.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10")); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var skipped = controller.NavigateAsync(CatalogPath.Parse("|\\L:0\\T:10")); var latest = controller.NavigateAsync(CatalogPath.Parse("|\\L:3\\T:10"));
        release.SetResult(); await Task.WhenAll(first, skipped, latest).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { "|\\L:2\\T:10", "|\\L:3\\T:10" }, requests); Assert.Equal("|\\L:3\\T:10", controller.Path.Value); Assert.Equal(104, Assert.Single(controller.Documents).DocumentId); Assert.False(controller.IsBusy);
    }

    [Fact]
    public async Task Closing_drains_accepted_work_and_rejects_new_commands()
    {
        using var store = CatalogWorkflowTests.Store(); var probe = new CatalogProbe(store); var controller = new CatalogViewModel(probe.Browser()); await controller.RefreshAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        probe.Documents = async (path, prefs, page, token) => { entered.SetResult(); await release.Task; return await store.ReadDocumentsAsync(path, prefs, page, default); };
        var read = controller.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10")); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
        await controller.NavigateAsync(CatalogPath.Parse("|\\L:3\\T:10")); release.SetResult(); await Task.WhenAll(read, close).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(controller.Documents); Assert.Equal(CatalogPath.Root, controller.Path);
    }

    [Fact]
    public async Task Original_display_limit_is_visible_without_creating_additional_visual_rows()
    {
        using var store = CatalogWorkflowTests.Store(new(1, CatalogGrouping.None), docs: Enumerable.Range(1, 205).Select(x => CatalogWorkflowTests.Doc(x)).ToArray());
        var probe = new CatalogProbe(store);
        probe.Documents = async (path, prefs, page, token) => (await store.ReadDocumentsAsync(path, prefs, page, token)) with { ReachedOriginalLimit = true };
        await using var model = new CatalogViewModel(probe.Browser());
        await model.RefreshAsync(); Assert.Equal(100, model.Documents.Count); Assert.Contains("исходный лимит", model.Status);
        Assert.False(Assert.Single(model.Roots).Loaded);
        await model.PageAsync(1); Assert.Equal(100, model.Offset); Assert.Equal(100, model.Documents.Count); Assert.Contains("исходный лимит", model.Status);
    }

    [Fact]
    public async Task Oversized_child_response_preserves_current_page_and_requires_explicit_settings_refresh()
    {
        using var store = CatalogWorkflowTests.Store(); var probe = new CatalogProbe(store);
        await using var model = new CatalogViewModel(probe.Browser());
        await model.RefreshAsync(); await model.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10"));
        var previous = model.Documents; var path = model.Path; var root = Assert.Single(model.Roots);
        probe.Children = (_, _, _, _) => throw new CatalogCapacityException(true);
        await model.ChildrenAsync(root);
        Assert.Same(previous, model.Documents); Assert.Equal(path, model.Path); Assert.False(root.Loaded);
        Assert.True(model.RequiresReconciliation); Assert.Contains("слишком велика", model.Status); Assert.False(model.IsBusy);
        probe.Children = null; await model.RefreshAsync(); Assert.False(model.RequiresReconciliation);
    }

    private sealed class CatalogProbe(SimulatedCatalogStore store) : ICatalogReader, IPinnedDocumentStore
    {
        public Func<CatalogPath, CatalogPreferences, PageRequest, CancellationToken, Task<CatalogDocumentPage>>? Documents { get; set; }
        public Func<CatalogPath, CatalogPreferences, PageRequest, CancellationToken, Task<CatalogNodePage>>? Children { get; set; }
        public CatalogBrowser Browser() => new(this, store, store, store, NullLogger<CatalogBrowser>.Instance);
        public Task<CatalogSession?> ReadSessionAsync(CancellationToken token) => store.ReadSessionAsync(token);
        public Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences prefs, PageRequest page, CancellationToken token) => (Children ?? store.ReadChildrenAsync)(path, prefs, page, token);
        public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences prefs, CancellationToken token) => store.LocateChildAsync(parent, child, prefs, token);
        public Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences prefs, CancellationToken token) => store.ReadRouteAsync(path, prefs, token);
        public Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences prefs, PageRequest page, CancellationToken token) => (Documents ?? store.ReadDocumentsAsync)(path, prefs, page, token);
        public Task<CatalogResolution> ResolveAsync(int id, CatalogPath path, CatalogPreferences prefs, CancellationToken token) => store.ResolveAsync(id, path, prefs, token);
        public Task<DocumentDetails?> ReadDetailsAsync(int id, CatalogPath path, CatalogPreferences prefs, CancellationToken token) => store.ReadDetailsAsync(id, path, prefs, token);
        public Task<CatalogDocumentPage> ReadLinkedAsync(int id, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => store.ReadLinkedAsync(id, direction, page, token);
        public Task<PinnedDocumentSettings?> ReadPinnedAsync(CancellationToken token) => store.ReadPinnedAsync(token);
        public Task<IReadOnlyList<CatalogDocument>> ReadPinnedRowsAsync(PinnedDocumentSettings value, CancellationToken token) => store.ReadPinnedRowsAsync(value, token);
        public Task<DocumentDetails?> ReadNodeDetailsAsync(DocumentNodeContext context, int id, CancellationToken token) => store.ReadNodeDetailsAsync(context, id, token);
        public Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value, PinnedDocumentSettings expected, CancellationToken token) => store.SavePinnedAsync(value, expected, token);
    }
}
