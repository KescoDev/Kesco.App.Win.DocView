using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>B02 source-scoped cross-page selection and complete-list sorting without WPF or SQL.</summary>
public sealed class WorkspaceListTests
{
    private static ArchiveViewModel Work(SimulatedArchiveReader store) => new(new(store, NullLogger<ArchiveBrowser>.Instance));
    private static ArchiveWorkspaceViewModel Workspace(ArchiveViewModel work, SimulatedCatalogStore store, WorkspaceDisplayViewModel? display = null) =>
        new(work, new(CatalogWorkflowTests.Browser(store)), display: display);

    [Fact]
    public async Task WholeWorkSortRunsBeforePagingAndResetsOffsetAndSelection()
    {
        var store = new SimulatedArchiveReader(); await using var work = Work(store); using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = Workspace(work, catalog); await work.RefreshAsync();
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]); await workspace.PageAsync(1);
        Assert.Equal(1, workspace.SelectedCount); Assert.Empty(workspace.VisibleSelection); Assert.Null(workspace.Details);
        await workspace.SortByAsync(DocumentSortField.DocumentId);
        Assert.Equal(0, workspace.Offset); Assert.Equal(1125, workspace.Documents[0].DocumentId); Assert.Equal(1026, workspace.Documents[^1].DocumentId);
        Assert.Equal(0, workspace.SelectedCount); await workspace.PageAsync(1); Assert.Equal(1025, workspace.Documents[0].DocumentId);
        await workspace.SortByAsync(DocumentSortField.DocumentId); Assert.Equal(1001, workspace.Documents[0].DocumentId);
    }

    [Fact]
    public async Task SelectionAcrossPagesCapturesBothAndNeverLoadsSingleCardForMultipleChoice()
    {
        var store = new SimulatedArchiveReader(); await using var work = Work(store); using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = Workspace(work, catalog); await work.RefreshAsync();
        var first = workspace.Documents[0]; await workspace.SelectDocumentsAsync([first]); await workspace.PageAsync(1);
        var last = workspace.Documents[0]; await workspace.SelectDocumentsAsync([last]);
        Assert.Equal(2, workspace.SelectedCount); Assert.Null(workspace.Details); Assert.Equal(new[] { 1001, 1101 }, workspace.CaptureWorkSelection().Select(x => x.DocumentId).Order());
        var send = await new ArchiveInteractionService(work).PrepareCapturedSendAsync(work.SelectedFolder!.Key, workspace.CaptureWorkSelection());
        Assert.Equal(2, send.Documents.Count); Assert.Null(send.NextDocumentId);
        await workspace.PageAsync(-1); Assert.Equal(first.DocumentId, Assert.Single(workspace.VisibleSelection).DocumentId); Assert.Null(workspace.Details);
        var capture = workspace.CaptureWorkSelection(); await workspace.ClearSelectionAsync(); Assert.Equal(2, capture.Length); Assert.Empty(workspace.VisibleSelection);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ArchiveInteractionService(work).PrepareCapturedSendAsync(new(99), capture));
    }

    [Fact]
    public async Task RefreshPrunesOffPageSelectionAndRetainsCurrentPageWithoutHiddenReads()
    {
        var store = new SimulatedArchiveReader(); await using var work = Work(store); using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = Workspace(work, catalog); await work.RefreshAsync();
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]); await workspace.PageAsync(1);
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]); await workspace.RefreshAsync();
        Assert.Equal(100, workspace.Offset); Assert.Equal(1101, Assert.Single(workspace.VisibleSelection).DocumentId);
        Assert.Equal(1, workspace.SelectedCount); Assert.Equal(1101, workspace.Details!.DocumentId);
    }

    [Fact]
    public async Task EndWorkSelectsSurvivingNeighbourAndClampsVanishedLastPage()
    {
        var store = new SimulatedArchiveReader(); await using var work = Work(store); using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = Workspace(work, catalog); await work.RefreshAsync();
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]);
        Assert.NotNull(await store.ApplyBatchAsync(new(1, [1001], [], EndWork: true), default)); await workspace.RefreshAsync();
        Assert.Equal(1002, Assert.Single(workspace.VisibleSelection).DocumentId); Assert.Equal(1002, workspace.Details!.DocumentId);
        await workspace.PageAsync(1); var remaining = workspace.Documents.Select(x => x.DocumentId).ToArray();
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]);
        Assert.NotNull(await store.ApplyBatchAsync(new(1, remaining, [], EndWork: true), default)); await workspace.RefreshAsync();
        Assert.Equal(0, workspace.Offset); Assert.Equal(100, workspace.Documents.Count); Assert.False(workspace.HasMore);
        Assert.DoesNotContain(workspace.VisibleSelection, x => remaining.Contains(x.DocumentId));
    }

    [Fact]
    public async Task ForeignRowInstancesAndPlaceholderNavigationDoNotChangeChoice()
    {
        var store = new SimulatedArchiveReader(); await using var work = Work(store); using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = Workspace(work, catalog); await work.RefreshAsync();
        var row = workspace.Documents[0]; await workspace.SelectDocumentsAsync([row]);
        await workspace.SelectDocumentsAsync([row with { }]); Assert.Equal(row.DocumentId, Assert.Single(workspace.VisibleSelection).DocumentId);
        await workspace.SelectAsync(new object()); Assert.Equal(1, workspace.SelectedCount);
        await workspace.GoToCatalogAsync(); Assert.Equal(0, workspace.SelectedCount); Assert.Empty(workspace.CaptureWorkSelection());
    }

    [Fact]
    public void EqualMetadataRefreshHasNewPresentationIdentityAndRetainsSelectionBySourceId()
    {
        var selection = new WorkspaceSelection();
        selection.SetContext(new WorkDocumentContext(new(1)), DocumentSort.Default);
        var original = new ArchiveDocumentRow(1, "", "", "", null, "", true, "", null, "Document.1", null);
        var refreshed = new ArchiveDocumentRow(1, "", "", "", null, "", true, "", null, "Document.1", null);
        Assert.NotEqual(original, refreshed);
        selection.ReplaceVisible([original], [original]);
        selection.Reconcile([refreshed]);
        Assert.Same(refreshed, Assert.Single(selection.Rows));
        Assert.Same(refreshed, Assert.Single(selection.Visible([refreshed])));
        Assert.Throws<ArgumentException>(() => selection.ReplaceVisible([refreshed], [original]));
    }

    [Fact]
    public void SelectionBoundIsAtomicAndContextChangesReleaseAllSnapshots()
    {
        var selection = new WorkspaceSelection(); var context = new WorkDocumentContext(new(1)); selection.SetContext(context, DocumentSort.Default);
        var page = Enumerable.Range(1, 1000).Select(i => new ArchiveDocumentRow(i, "", "", "", null, "", true, "", null, "row." + i, null)).ToArray();
        selection.ReplaceVisible(page, page); Assert.Equal(1000, selection.Count);
        var extra = new ArchiveDocumentRow(1001, "", "", "", null, "", true, "", null, "row.1001", null);
        Assert.Throws<ArgumentException>(() => selection.ReplaceVisible([extra], [extra])); Assert.Equal(1000, selection.Count);
        selection.SetContext(new WorkDocumentContext(new(2)), DocumentSort.Default); Assert.Empty(selection.Rows);
        selection.ReplaceVisible([extra], [extra]); selection.SetContext(new WorkDocumentContext(new(2)), DocumentSort.Default.Click(DocumentSortField.Title)); Assert.Equal(0, selection.Count);
    }

    [Fact]
    public async Task CatalogFullSortHasStableTiesAndBackRestoresSourceStyle()
    {
        var documents = Enumerable.Range(1, 205).Select(id => CatalogWorkflowTests.Doc(id) with
        { Row = CatalogWorkflowTests.Doc(id).Row with { Title = "Same", DocumentDate = id % 2 == 0 ? null : new DateTime(2026, 10, 1) } }).ToArray();
        using var catalog = CatalogWorkflowTests.Store(new(1, CatalogGrouping.None), pins: "1", docs: documents);
        await using var work = Work(new()); await using var display = new WorkspaceDisplayViewModel(null, NullLogger.Instance); await display.InitializeAsync();
        display.SetProfile(WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Catalog) with { Sort = DocumentSort.Default.Click(DocumentSortField.DocumentId) });
        await using var workspace = Workspace(work, catalog, display); await work.RefreshAsync(); await workspace.GoToCatalogAsync();
        Assert.Equal(205, workspace.Documents[0].DocumentId); await workspace.PageAsync(1); Assert.Equal(105, workspace.Documents[0].DocumentId);
        await workspace.SetSortAsync(DocumentSort.Default.Click(DocumentSortField.Title)); Assert.Equal(1, workspace.Documents[0].DocumentId); Assert.Equal(100, workspace.Documents[^1].DocumentId);
        await workspace.SetSortAsync(DocumentSort.Default.Click(DocumentSortField.DocumentDate)); Assert.Equal(1, workspace.Documents[0].DocumentId); Assert.Equal(199, workspace.Documents[^1].DocumentId);
        await workspace.SelectAsync(Assert.Single(workspace.Catalog.PinnedNodes)); Assert.Equal(DocumentListStyle.Document, workspace.ListStyle);
        await workspace.BackAsync(); Assert.Equal(DocumentListStyle.Catalog, workspace.ListStyle); Assert.Equal(display.Profile(DocumentListStyle.Catalog).Sort, workspace.Sort);
    }

    [Fact]
    public async Task SupersededNoncooperativeSortCannotReplaceTheLastPageOrPersistedPreference()
    {
        var reader = new DelayedSortReader(); await using var work = new ArchiveViewModel(new(reader, NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store(); await using var display = new WorkspaceDisplayViewModel(null, NullLogger.Instance); await display.InitializeAsync();
        await using var workspace = Workspace(work, catalog, display); await work.RefreshAsync();
        var obsolete = workspace.SetSortAsync(DocumentSort.Default.Click(DocumentSortField.Title));
        await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var latest = DocumentSort.Default.Click(DocumentSortField.DocumentId); var current = workspace.SetSortAsync(latest);
        reader.Release.TrySetResult(); await Task.WhenAll(obsolete, current).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(1125, workspace.Documents[0].DocumentId); Assert.Equal(latest, workspace.Sort);
        Assert.Equal(latest, display.Profile(DocumentListStyle.Work).Sort); Assert.False(workspace.IsBusy); Assert.Empty(workspace.Error);
    }

    private sealed class DelayedSortReader : IArchiveReader
    {
        private readonly SimulatedArchiveReader inner = new();
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken token) => inner.GetWorkspaceAsync(token);
        public Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int id, CancellationToken token) => inner.GetDocumentAsync(folder, id, token);
        public async Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken token)
        {
            if (page.Sort.Terms.FirstOrDefault()?.Field == DocumentSortField.Title)
            { Started.TrySetResult(); await Release.Task; return await inner.GetDocumentsAsync(folder, page, CancellationToken.None); }
            return await inner.GetDocumentsAsync(folder, page, token);
        }
    }
}
