using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using PageFrame = DocView.Imaging.Contracts.PageFrame;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Search selection recovery with deliberately late, failed and cancelled provider reads.</summary>
public sealed class SearchWorkflowRecoveryTests
{
    private static DocumentDetails Card(int id) => new(id, "Synthetic", "", "", null, "", 0, null, new(2026, 10, 1), new(2026, 10, 1));
    private static FoundCriteriaSearch Query => new([new DocumentIdsCriterion([1, 2])], FoundSearchMode.Replace);
    private static SearchResultsBrowser Browser(Reader reader) => new(reader, NullLogger<SearchResultsBrowser>.Instance);
    [Fact]
    public async Task LateMetadataCannotRestoreOldSelectionAndSuccessfulChoiceClearsPriorError()
    {
        var reader = new Reader(); await using var picker = new SearchDocumentPickerViewModel(Browser(reader), 1, Query);
        await picker.LoadPageAsync(); reader.FailCard = true; await picker.SelectAsync(2);
        Assert.NotEmpty(picker.Status); Assert.False(picker.CanAccept);
        reader.FailCard = false; reader.HoldCard = true; Task old = picker.SelectAsync(1);
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task newer = picker.SelectAsync(2); Assert.Null(picker.Details); Assert.False(picker.CanAccept);
        reader.ReleaseCard.SetResult(Card(1)); await Task.WhenAll(old, newer).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, picker.Details?.DocumentId); Assert.Empty(picker.Status); Assert.True(picker.CanAccept);
    }
    [Fact]
    public async Task InitialReadCancelledByCloseCannotPublishAndFreshPickerCanOpen()
    {
        var reader = new Reader { HoldPage = true }; var picker = new SearchDocumentPickerViewModel(Browser(reader), 1, Query);
        Task load = picker.LoadPageAsync(); await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task close = picker.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
        reader.ReleasePage.SetResult(new([new(1, "Synthetic", "", "", null)], false));
        await Task.WhenAll(load, close).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(picker.Documents); Assert.False(picker.Loaded); Assert.False(picker.CanAccept);
        reader.HoldPage = false; await using var fresh = new SearchDocumentPickerViewModel(Browser(reader), 1, Query);
        await fresh.LoadPageAsync(); Assert.True(fresh.Loaded); Assert.Null(fresh.SelectedId);
    }
    [Fact]
    public async Task FailedInitialReadCanRetryWithoutImplicitSelectionOrBroaderQuery()
    {
        var reader = new Reader { FailPage = true }; await using var picker = new SearchDocumentPickerViewModel(Browser(reader), 1, Query);
        await picker.LoadPageAsync(); Assert.False(picker.Loaded); Assert.NotEmpty(picker.Status);
        var scope = picker.Context; reader.FailPage = false; await picker.LoadPageAsync();
        Assert.Same(scope, picker.Context); Assert.True(picker.Loaded); Assert.Null(picker.SelectedId); Assert.False(picker.CanAccept);
    }
    [Fact]
    public async Task SuccessfulSelectionKeepsPageIntegrityDiagnosisWhileClearingSelectionError()
    {
        var reader = new Reader { IntegrityProblem = true }; await using var picker = new SearchDocumentPickerViewModel(Browser(reader), 1, Query);
        await picker.LoadPageAsync(); string diagnosis = picker.Status;
        Assert.Contains("целостности", diagnosis); reader.FailCard = true; await picker.SelectAsync(1);
        Assert.NotEqual(diagnosis, picker.Status); reader.FailCard = false; await picker.SelectAsync(2);
        Assert.Equal(diagnosis, picker.Status);
    }
    [Fact]
    public async Task LatePaintCannotPublishAfterSurfaceSelectionChangesAndOldPixelsClearImmediately()
    {
        var reader = new Reader(); using var catalogStore = CatalogWorkflowTests.Store(); catalogStore.SearchSource = reader;
        var images = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        images.Set(new(1, 10, true, [DocumentViewerContentTests.Image(10)]));
        images.Set(new(2, 20, true, [DocumentViewerContentTests.Image(20, 2)]));
        await using var renderer = new TaggedRenderer();
        var preview = new PreviewViewModel(new DocumentContentCatalog(images, images, renderer, NullLogger<DocumentContentCatalog>.Instance));
        await using var surface = new SearchDocumentPickerSurface(CatalogWorkflowTests.Browser(catalogStore), Browser(reader), preview);
        var scope = new AdHocQueryDocumentContext(1, Query);
        Task old = surface.SelectAsync(scope, DocumentViewerContentTests.Details(1));
        await renderer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task newer = surface.SelectAsync(scope, DocumentViewerContentTests.Details(2));
        Assert.Null(preview.Frame); Assert.Equal(2, surface.AnchorDocumentId);
        renderer.Release.SetResult(); await Task.WhenAll(old, newer).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, preview.ContentDocumentId); Assert.Equal(20, Assert.IsType<PageFrame>(preview.Frame).Pixels[0]);
        await surface.SelectAsync(scope, null); Assert.Null(preview.Frame); Assert.Equal(0, surface.AnchorDocumentId);
    }
    [Fact]
    public async Task EditReopensExactReviewedDraftAndDisposesOldPickerBeforeReturning()
    {
        var reader = new Reader(); var editor = new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter());
        const string reviewedXml = "<Options future='keep'><Option name='КодДокумента' value='01,2' /></Options>";
        int edits = 0; SearchDocumentPickerViewModel? first = null;
        var views = new DocumentSelectionViews((_, xml, _) =>
        {
            if (++edits == 2) { Assert.Equal(reviewedXml, xml); return Task.FromResult<ReviewedDocumentSelection?>(null); }
            return Task.FromResult<ReviewedDocumentSelection?>(new(reviewedXml, Query, "Synthetic"));
        }, _ => Task.FromResult(false), (picker, _, _) => { first = picker; return Task.FromResult(new DocumentSelectionDecision(true, null)); });
        var model = new SourceDocumentSelectionViewModel(new(editor), Browser(reader), views, NullLogger.Instance);
        Assert.Null(await model.ChooseAsync(1, "", default)); Assert.Equal(2, edits); Assert.False(model.IsBusy);
        Assert.NotNull(first); Assert.Null(await first.AcceptAsync()); Assert.Equal(reviewedXml, model.DraftXml); Assert.Null(model.SelectedContext);
    }
    private sealed class Reader : ISearchResultsReader
    {
        internal bool HoldCard, HoldPage, FailCard, FailPage, IntegrityProblem;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<DocumentDetails?> ReleaseCard = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<FoundDocumentPage> ReleasePage = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token)
        {
            if (HoldPage) { Entered.TrySetResult(); return ReleasePage.Task; }
            if (FailPage) throw new IOException("Synthetic read failure");
            return Task.FromResult(new FoundDocumentPage([new(1, "Synthetic", "", "", null) { ContentMissing = IntegrityProblem }, new(2, "Synthetic", "", "", null)], false));
        }
        public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int id, CancellationToken token)
        {
            if (FailCard) throw new IOException("Synthetic card failure");
            if (HoldCard && id == 1) { Entered.TrySetResult(); return ReleaseCard.Task; }
            return Task.FromResult<DocumentDetails?>(Card(id));
        }
        public Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token) => Task.FromResult(new SavedQueryPage([], false));
        public Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int queryId, CancellationToken token) => Task.FromResult<SavedQuerySnapshot?>(null);
    }
    private sealed class TaggedRenderer : IImagePageRenderer
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        {
            if (image.ImageId == 10) { Entered.TrySetResult(); await Release.Task; }
            return new(image.DeclaredPages, 1, 1, [(byte)image.ImageId, 0, 0, 255], 0);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
