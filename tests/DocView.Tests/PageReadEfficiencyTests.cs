using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class PageReadEfficiencyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WholeViewerUsesLoadedDisplayAndRejectsActualChangeNotificationDuringRender(bool change)
    {
        var signatures = new DocumentSignatureServiceTests.Store();
        signatures.Current = signatures.Current with { Properties = signatures.Current.Properties with { Signatures = [] } };
        var signatureService = DocumentSignatureServiceTests.Service(signatures);
        var pages = new Pages();
        var overlays = new DocumentStampOverlayService(pages, signatureService, NullLogger<DocumentStampOverlayService>.Instance, null!, null!);
        var source = new Source();
        var composer = new DocumentStampPageComposer(source, signatureService, overlays, NullLogger<DocumentStampPageComposer>.Instance);
        var catalog = new DocumentContentCatalog(source, source, source, NullLogger<DocumentContentCatalog>.Instance, overlays: composer);
        await catalog.PrepareThumbnailsAsync(signatures.Current.Scope.Origin,source.Image,default);
        if(change) source.AfterRender = () => { source.Rotation=1; catalog.InvalidateDisplay(signatures.Current.Scope.Origin,1,"ActualChangeNotification"); };
        if (change) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.RenderAsync(signatures.Current.Scope.Origin, source.Image, 0, 1600, 1600, 0, default));
        else Assert.NotNull(await catalog.RenderAsync(signatures.Current.Scope.Origin, source.Image, 0, 1600, 1600, 0, default));
        Assert.Equal(1, source.PageReads); Assert.Equal(0, signatures.Reads); Assert.Equal(1, pages.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StampArtworkIsReadOnceAndNativeWorkIsBracketedByFreshSignatures(bool changeDuringComposition)
    {
        var signatures = new DocumentSignatureServiceTests.Store();
        var stamp = new DocumentPropertySignature(71, 10, 1, 1, new(2026, 1, 1), 100, 9, 1, 0, 0, 100, 0);
        signatures.Current = signatures.Current with
        {
            Properties = signatures.Current.Properties with { Signatures = [stamp] },
            Rows = [new(71, 1, 1, stamp.SignedAt, DocumentSignatureKind.Stamp, "", "", "", true)]
        };
        var pages = new Pages { Rows = [new(stamp, 3)] };
        var compositor = new Compositor();
        if (changeDuringComposition) compositor.After = () => signatures.Current = signatures.Current with { ContentRevision = "changed during native composition" };
        var service = new DocumentStampOverlayService(pages, DocumentSignatureServiceTests.Service(signatures),
            NullLogger<DocumentStampOverlayService>.Instance, compositor, null!);
        var frame = new PageFrame(2, 1, 1, [0, 0, 0, 255], 0)
            { StampView = new(new(1, 1, 96, 96), new(1, 0, 0, 1, 0, 0), 0, 0) };
        var result = await service.ComposeCurrentPageAsync(signatures.Current.Scope, 1, 0, frame, 0, default);
        Assert.Equal(changeDuringComposition ? DocumentStampReviewOutcome.Conflict : DocumentStampReviewOutcome.Available, result.Outcome);
        Assert.Equal(1, pages.ArtworkReads); Assert.Equal(2, pages.Reads); Assert.Equal(2, signatures.Reads);
        if (changeDuringComposition) Assert.Null(result.Frame); else Assert.NotNull(result.Frame);
    }

    [Fact]
    public async Task CurrentStampCompositionSharesInitialReviewButStillRechecksAfterward()
    {
        var signatures = new DocumentSignatureServiceTests.Store();
        signatures.Current = signatures.Current with { Properties = signatures.Current.Properties with { Signatures = [] } };
        var pages = new Pages(); var service = new DocumentStampOverlayService(pages, DocumentSignatureServiceTests.Service(signatures),
            NullLogger<DocumentStampOverlayService>.Instance, null!, null!);
        var frame = new PageFrame(2, 1, 1, [0, 0, 0, 255], 0);
        var result = await service.ComposeCurrentPageAsync(signatures.Current.Scope, 1, 0, frame, 0, default);
        Assert.Equal(DocumentStampReviewOutcome.Available, result.Outcome);
        Assert.Same(frame.Pixels, result.Frame!.Pixels);
        Assert.Equal(2, signatures.Reads); Assert.Equal(2, pages.Reads);
        await service.ComposeCurrentPageAsync(signatures.Current.Scope, 2, 0, frame, 0, default);
        Assert.Equal(4, signatures.Reads); Assert.Equal(4, pages.Reads); // No cross-page metadata cache.
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("denied")]
    [InlineData("rotation")]
    public async Task CurrentStampCompositionRejectsChangesBetweenReviews(string change)
    {
        var signatures = new DocumentSignatureServiceTests.Store();
        signatures.Current = signatures.Current with { Properties = signatures.Current.Properties with { Signatures = [] } };
        var pages = new Pages();
        pages.AfterRead = () =>
        {
            if (change == "signature") signatures.Current = signatures.Current with { ContentRevision = "changed" };
            if (change == "denied") signatures.Missing = true;
            if (change == "rotation") pages.Rotation = 90;
        };
        var service = new DocumentStampOverlayService(pages, DocumentSignatureServiceTests.Service(signatures),
            NullLogger<DocumentStampOverlayService>.Instance, null!, null!);
        var result = await service.ComposeCurrentPageAsync(signatures.Current.Scope, 1, 0, new(2, 1, 1, [0, 0, 0, 255], 0), 0, default);
        Assert.Equal(change == "denied" ? DocumentStampReviewOutcome.Denied : DocumentStampReviewOutcome.Conflict, result.Outcome);
        Assert.Null(result.Frame);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("denied")]
    [InlineData("properties")]
    [InlineData("image")]
    public async Task EditorReadUsesLoadedSnapshotAndExplicitRefreshObservesChanges(string change)
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync();
        var state = await EditingFixture.State(owner); int reads = 0;
        fixture.Properties.BeforeRead = _ => { reads++; return Task.CompletedTask; };
        fixture.AfterRender = () =>
        {
            if (change == "denied") fixture.Properties.Denied = true;
            if (change == "properties") fixture.Properties.Current = fixture.Properties.Current! with
                { Values = fixture.Properties.Current.Values with { Description = "changed during render" } };
            if (change == "image") fixture.Content.Set(new(1, 10, false, [fixture.Image with { Bytes = fixture.Image.Bytes + 1 }]));
            return Task.CompletedTask;
        };
        var result = await owner.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 1600, 1600), default);
        Assert.Equal(EditingRequestOutcome.Unchanged,result.Outcome); Assert.NotNull(result.Rendered); Assert.Equal(0,reads);
        var refreshed=await owner.ExecuteAsync(new RevalidateEditing(),default);
        Assert.True(reads>0);
        Assert.Equal(change == "unchanged" ? DocumentEditingAvailability.Available : change == "denied" ? DocumentEditingAvailability.Denied : DocumentEditingAvailability.Conflict,refreshed.State!.Availability);
    }

    sealed class Pages : IDocumentStampOverlayReader, IDocumentImageStampReader
    {
        internal int Reads, Rotation, ArtworkReads;
        internal DocumentStampOverlay[] Rows = [];
        internal Action? AfterRead;
        public Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope,CancellationToken token)
        { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult<IReadOnlyList<DocumentStampOverlaySource>?>([]); }
        public Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope, int page, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Reads++;
            var result = new DocumentStampPageSource(page, Rotation, Rows); AfterRead?.Invoke();
            return Task.FromResult<DocumentStampPageSource?>(result);
        }
        public Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope, int page, int signatureId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); ArtworkReads++; return Task.FromResult<DocumentStampOverlaySource?>(new(Rows.Single(), [1, 2, 3])); }
    }
    sealed class Compositor : IStampPageCompositor
    {
        internal Action? After;
        public async Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampPageSpace page, AnnotationRasterTransform transform,
            int count, IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token)
        {
            int actual = 0; await foreach (var layer in layers.WithCancellation(token)) { actual++; Assert.Equal(3, layer.Encoded.Length); }
            Assert.Equal(count, actual); After?.Invoke(); return frame with { SourceEvidence = null };
        }
    }
    sealed class Source : IDocumentContentReader, IArchiveLocationProvider, IImagePageRenderer, IDocumentImageRotationReader
    {
        internal readonly DocumentImageMetadata Image = DocumentViewerContentTests.Image(pages: 2);
        internal int PageReads, Rotation;
        internal Action? AfterRender;
        public Task<IReadOnlyDictionary<int,int>> ReadImageRotationsAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
            => Task.FromResult<IReadOnlyDictionary<int,int>>(new Dictionary<int,int>{{0,Rotation}});
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
            => Task.FromResult<DocumentContentSnapshot?>(new(1, 10, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int image, int page, CancellationToken token)
        { PageReads++; token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentImagePage?>(new(Image, Rotation)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
            => Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Synthetic", "C:\\synthetic", true)]);
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token)
        { token.ThrowIfCancellationRequested(); AfterRender?.Invoke(); return Task.FromResult(new PageFrame(2, 1, 1, [0, 0, 0, 255], 0)); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
