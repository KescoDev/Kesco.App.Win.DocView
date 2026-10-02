using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Search-specific directories keep bounded observations, explicit choices and separately observable recent-use writes.</summary>
public sealed class SourceSearchDirectoryTests
{
    private static SearchEditorOption Person(string value = "", string? hidden = null) =>
        new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter()).Apply("<Options/>", null, "ЛицаКонтрагенты",
            hidden is null ? new Dictionary<string, string> { ["value"] = value } : new() { ["value"] = value, ["PersonArea"] = hidden }).Options.Single();
    private static SimulatedCatalogStore People() => new([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
    {
        SearchPersonDirectory = [new(1, "Alpha", "alpha"), new(2, "Beta", "beta"), new(3, "Alpha hidden from recents", "alpha other")],
        InitialRecentPersons = [1]
    };

    [Fact]
    public async Task EmployeeTypingDoesNotSelectAndEnterRequiresEveryExpressionToBeUnambiguous()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
        { SearchEmployeeDirectory = [new(1, "Alpha", 4, "Alpha", "One", "", "Alpha", "One"), new(2, "Beta", 0, "Beta", "Two", "", "Beta", "Two"), new(3, "Alpha removed", 5, "Alpha", "Three", "", "Alpha", "Three")] };
        var accepted = new List<IReadOnlyList<LookupEntry>>();
        await using var input = new SearchEmployeeInputController(CatalogWorkflowTests.Browser(store), accepted.Add);
        await input.InputAsync("Alpha"); Assert.Empty(accepted); Assert.Equal(1, Assert.Single(input.Candidates).Id);
        await input.InputAsync("Alpha;missing", confirm: true); Assert.Empty(accepted);
        await input.InputAsync("Alpha;Beta;Alpha", confirm: true);
        Assert.Equal(new[] { 1, 2 }, Assert.Single(accepted).Select(x => x.Id));
        var old = input.Candidates[0]; await input.InputAsync("missing"); input.Choose(old); Assert.Single(accepted);
        await input.InputAsync("Alpha;", confirm: true); Assert.Single(accepted);
    }

    [Fact]
    public async Task PersonTypingReadsOnlyRecentsAndExplicitFindPublishesChoiceBeforeIndependentHistory()
    {
        using var store = People(); var browser = CatalogWorkflowTests.Browser(store);
        await using var controller = new SearchPersonEditorController(Person("000999,bad"), browser);
        await controller.InputAsync("Al"); Assert.Equal(1, Assert.Single(controller.Candidates).Id);
        Assert.Equal("000999,bad", controller.Attributes()["value"]);
        Assert.False(await controller.FindAsync("Al")); Assert.Equal("000999,bad,1", controller.Attributes()["value"]);
        Assert.True(await controller.FindAsync("Beta")); // Not in recents: request the deferred full directory.
        await controller.AddAsync([new(2, "Beta")]); controller.Remove([controller.Items.Last()]);
        Assert.Equal("000999,bad,1", controller.Attributes()["value"]);
        Assert.Equal(2, Assert.Single((await browser.RecentPersonsAsync("Beta", new(), default)).Items).Id);
    }

    [Fact]
    public async Task HiddenPersonConstraintsPreventSimpleListEditsWithoutDroppingImportedXml()
    {
        using var store = People(); await using var controller = new SearchPersonEditorController(Person("001,bad", "42"), CatalogWorkflowTests.Browser(store));
        await controller.InputAsync("Al"); await controller.AddAsync([new(2, "Beta")]); controller.Remove(controller.Items.ToArray()); controller.Every = true;
        Assert.True(controller.HasHiddenConstraints); Assert.Empty(controller.Candidates);
        Assert.Equal("001,bad", controller.Attributes()["value"]); Assert.Single(controller.Attributes());
    }

    [Fact]
    public async Task RecentWriteFailureKeepsChoiceAndDoesNotRetryOrAuthorizeAnotherQueuedChoice()
    {
        using var store = People(); var probe = new PersonProbe(store);
        var browser = new CatalogBrowser(store, probe, store, store, NullLogger<CatalogBrowser>.Instance);
        await using var controller = new SearchPersonEditorController(Person(), browser);
        var accepted = controller.AddAsync([new(1, "Alpha")]); await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var repeated = controller.AddAsync([new(2, "Beta")]); Assert.Same(accepted, repeated);
        Assert.Throws<InvalidOperationException>(() => controller.Attributes());
        probe.Release.TrySetException(new IOException("Synthetic unknown write outcome")); await accepted;
        Assert.Equal(1, probe.Writes); Assert.Equal("1", controller.Attributes()["value"]); Assert.False(controller.IsBusy);
        Assert.Contains("не подтверждён", controller.Status);
    }

    [Fact]
    public async Task ClosingPersonEditorCancelsAndDrainsAcceptedHistoryWrite()
    {
        using var store = People(); var probe = new PersonProbe(store);
        var controller = new SearchPersonEditorController(Person(), new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance));
        var accepted = controller.AddAsync([new(1, "Alpha")]); await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await controller.DisposeAsync(); await accepted;
        Assert.True(probe.Cancelled); Assert.False(controller.IsBusy); Assert.Equal(1, probe.Writes);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.AddAsync([new(2, "Beta")]));
    }

    [Fact]
    public async Task PrintedFormFilterAndTypeHaveDistinctScopeAndPaginationRejectsStaleChoices()
    {
        using var store = new SimulatedCatalogStore([], [new(1, null, "Contract"), new(2, null, "Invoice")], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
        { PrintedForms = Enumerable.Range(1, 105).Select(i => new SimulatedPrintableForm(i, 1, $"Form {i:000}")).Append(new(201, 2, "Form 001")).ToArray() };
        await using var picker = new PrintedFormPickerController(CatalogWorkflowTests.Browser(store));
        await picker.FilterAsync("", true, true); Assert.Equal(100, picker.Forms.Count); Assert.True(picker.HasMoreForms);
        Assert.Empty(picker.Selected); Assert.Throws<InvalidOperationException>(() => picker.Accept());
        var stale = picker.Forms[0]; picker.Select([stale]); await picker.PageAsync(false, 1);
        Assert.Equal(5, picker.Forms.Count); Assert.Empty(picker.Selected); Assert.Throws<ArgumentException>(() => picker.Select([stale]));
        await picker.FilterAsync("Contract", true, true); Assert.Empty(picker.Forms);
        await picker.SelectTypeAsync(Assert.Single(picker.Types)); Assert.Equal(1, picker.TypeId); Assert.Equal(100, picker.Forms.Count);
        await picker.FilterAsync("001", false, true); Assert.Null(picker.TypeId); Assert.Equal("Form 001", Assert.Single(picker.Forms).Caption);
        picker.Select(picker.Forms); Assert.Equal("Form 001", Assert.Single(picker.Accept()));
    }

    [Fact]
    public async Task StorageRestoresOnlyRequiredSiblingPagesAndPagingDetachesOldSelection()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
        { StorageDirectory = Enumerable.Range(1, 230).Select(i => new SimulatedStorageDirectoryEntry(i, null, $"Root {i}", i)).Append(new(1000, 210, "Child", 1)).ToArray() };
        await using var picker = new StoragePickerController(CatalogWorkflowTests.Browser(store));
        await picker.InitializeAsync(1000); Assert.Equal(200, picker.Root.Offset); Assert.Equal(30, picker.Root.Children.Count);
        var parent = picker.Root.Children.Single(x => x.Entry!.Id == 210); Assert.True(parent.IsExpanded);
        Assert.Equal(1000, picker.Accept().Id); Assert.All(picker.Root.Children.Where(x => x != parent), x => Assert.False(x.Loaded));
        var old = picker.Selected; await picker.PageAsync(picker.Root, -1); Assert.Null(picker.Selected);
        picker.Select(old); Assert.Null(picker.Selected); Assert.Throws<InvalidOperationException>(() => picker.Accept());
        await picker.InitializeAsync(9999); Assert.Null(picker.Selected); Assert.Contains("не заменено", picker.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CyclicOrOrphanStorageRouteIsReportedWithoutChoosingAnotherStorage(bool cycle)
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
        { StorageDirectory = [new(1, 2, "Broken", 1), new(2, cycle ? 1 : 999, "Parent", 2)] };
        await using var picker = new StoragePickerController(CatalogWorkflowTests.Browser(store));
        await picker.InitializeAsync(1); Assert.False(picker.IsBusy); Assert.Null(picker.Selected); Assert.Empty(picker.Root.Children);
        Assert.Contains("повреждена", picker.Status);
    }

    private sealed class PersonProbe(SimulatedCatalogStore store) : ILookupReader, ISearchPersonDirectory
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Writes { get; private set; }
        internal bool Cancelled { get; private set; }
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => store.ReadLookupAsync(kind, text, page, token);
        public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token) => store.ReadRecentPersonsAsync(search, page, token);
        public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => store.ReadSearchPersonNamesAsync(ids, token);
        public async Task<bool> RememberSearchPersonAsync(int id, CancellationToken token)
        {
            Writes++; Entered.TrySetResult();
            try { return await Release.Task.WaitAsync(token); }
            catch (OperationCanceledException) { Cancelled = true; throw; }
        }
    }
}
