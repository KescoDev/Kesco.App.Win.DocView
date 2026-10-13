using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class InitialPageRead57Tests
{
    [Fact]
    public async Task SameInitialRequestSkipsOnlyDuplicatePreRenderSourceAndCopiesAndNeverFinalCheck()
    {
        var port = new Port(); var catalog = Catalog(port); using var request = new CancellationTokenSource();
        var loaded = await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope, port.Image, request.Token);
        Assert.Equal(1, port.Pages); Assert.Equal(1, port.Copies);
        await catalog.RenderPreparedInitialPageAsync(DocumentViewerContentTests.Scope, port.Image, 0, 100, 100, 0, loaded, request.Token);
        Assert.Equal(2, port.Pages); Assert.Equal(1, port.Copies); Assert.Equal(1, port.Renders);
        await catalog.RenderPreparedInitialPageAsync(DocumentViewerContentTests.Scope, port.Image, 0, 100, 100, 0, loaded, request.Token);
        Assert.Equal(4, port.Pages); Assert.Equal(2, port.Copies); Assert.Equal(2, port.Renders);
    }
    [Theory]
    [InlineData("token")]
    [InlineData("catalog")]
    [InlineData("context")]
    [InlineData("page")]
    public async Task DifferentScopeOrRequestCannotBorrowInitialReview(string difference)
    {
        var port = new Port(); var catalog = Catalog(port); using var first = new CancellationTokenSource(); using var second = new CancellationTokenSource();
        var loaded = await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope, port.Image, first.Token);
        await (difference == "catalog" ? Catalog(port) : catalog).RenderPreparedInitialPageAsync(
            difference == "context" ? new DocumentNodeContext(1) : DocumentViewerContentTests.Scope, port.Image,
            difference == "page" ? 1 : 0, 100, 100, 0, loaded, difference == "token" ? second.Token : first.Token);
        Assert.Equal(3, port.Pages); Assert.Equal(2, port.Copies); Assert.Equal(1, port.Renders);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostRenderAccessOrRevisionChangeStillRefusesPublication(bool revoked)
    {
        var port = new Port(); var catalog = Catalog(port); using var request = new CancellationTokenSource();
        var loaded = await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope, port.Image, request.Token);
        port.AfterRender = () => { if (revoked) port.Revoked = true; else port.Image = port.Image with { ModifiedAt = port.Image.ModifiedAt.AddMinutes(1) }; };
        await Assert.ThrowsAsync<DocumentContentException>(() => catalog.RenderPreparedInitialPageAsync(DocumentViewerContentTests.Scope,
            DocumentViewerContentTests.Image(), 0, 100, 100, 0, loaded, request.Token));
        Assert.Equal(2, port.Pages); Assert.Equal(1, port.Copies); Assert.Equal(1, port.Renders);
    }
    private static DocumentContentCatalog Catalog(Port port) => new(port, port, port, NullLogger<DocumentContentCatalog>.Instance);
    private sealed class Port : IDocumentContentReader, IArchiveLocationProvider, IImagePageRenderer
    {
        internal DocumentImageMetadata Image = DocumentViewerContentTests.Image();
        internal int Pages, Copies, Renders;
        internal bool Revoked; internal Action? AfterRender;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
            => Task.FromResult<DocumentContentSnapshot?>(new(1, 10, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int image, int page, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Pages++; return Task.FromResult<DocumentImagePage?>(Revoked ? null : new(Image, 0)); }
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Copies++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Fixture", "C:\\fixture", true)]); }
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int w, int h, int rotation, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Renders++; AfterRender?.Invoke(); return Task.FromResult(new PageFrame(3, 1, 1, [0, 0, 0, 255], 0)); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
