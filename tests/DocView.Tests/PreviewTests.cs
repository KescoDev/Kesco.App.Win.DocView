using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class PreviewTests
{
    private static DocumentDetails Details(int id) => new(id, "Synthetic", "PDF", "1", null, "", 0, id, default, default);
    private static readonly PageFrame Frame = new(3, 1, 1, [0, 0, 0, 255], 0);
    private static DocumentPreview UseCase(Catalog catalog, Renderer renderer) => new(catalog, renderer, NullLogger<DocumentPreview>.Instance);

    [Fact]
    public async Task MainImageContextPrecedesDecodeAndRefreshCanIntroduceImage()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer();
        await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        Assert.False(model.HasImageContext);
        await model.SelectDocumentAsync(new(1), Details(10) with { MainImageId = null });
        Assert.False(model.HasImageContext);
        renderer.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = model.RefreshCurrentAsync(new(1), Details(10));
        Assert.True(model.HasImageContext); Assert.Null(model.Frame);
        model.Clear(); renderer.Pending.SetResult(Frame); await pending;
        Assert.False(model.HasImageContext); Assert.Null(model.Frame);
    }

    [Fact]
    public async Task LoadedMainImageUsesPreparedRotationAndOnlyExplicitRefreshRechecksVisibility()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer(); var preview = UseCase(catalog, renderer);
        await preview.LoadAsync(new(1), 10, 2, 1600, 1600, 3, default);
        Assert.Equal((2, 0), renderer.Requests.Single()); Assert.Equal(3, catalog.Calls);
        catalog.Visible = false; preview.InvalidateDisplay(new WorkDocumentContext(new(1)),10);
        Assert.Null(await preview.LoadAsync(new(1), 10, 0, 1600, 1600, 0, default));
        Assert.Single(renderer.Requests); Assert.Equal(4, catalog.Calls);
    }

    [Fact]
    public async Task PageBoundsAndSourceChangesClearPreviousPixelsAndErrors()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer(); await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        await model.SelectDocumentAsync(new(1), Details(10));
        await model.ChangePageAsync(-1); Assert.Single(renderer.Requests);
        await model.ChangePageAsync(1); Assert.Equal(1, model.PageIndex);
        await model.RotateAsync(); Assert.Equal(1, model.QuarterTurns);
        renderer.Error = true; await model.ChangePageAsync(1);
        Assert.Null(model.Frame); Assert.Equal("Synthetic safe error", model.Status);
        await model.SelectDocumentAsync(new(1), Details(11) with { MainImageId = null });
        Assert.Null(model.Frame); Assert.Equal(0, model.PageIndex); Assert.False(model.IsBusy);
        Assert.DoesNotContain("Synthetic safe error", model.Status);
    }

    [Fact]
    public async Task DirectPageSelectionValidatesWithoutLosingTheFrameAndPublishesCoherentState()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer(); await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        await model.SelectDocumentAsync(new(1), Details(10));
        var original = model.Frame;
        foreach (string invalid in new[] { "0", "4", "-1", "abc", "999999999999999" })
        { await model.GoToPageAsync(invalid); Assert.Same(original, model.Frame); Assert.Equal(0, model.PageIndex); }
        Assert.Single(renderer.Requests);
        await model.GoToPageAsync("1"); Assert.StartsWith("Страница 1 из 3", model.Status); Assert.Single(renderer.Requests);
        int indexWhenFrameArrived = -1;
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.Frame) && model.Frame is not null) indexWhenFrameArrived = model.PageIndex; };
        await model.GoToBoundaryAsync(true); Assert.Equal(2, model.PageIndex); Assert.Equal(2, indexWhenFrameArrived);
        Assert.Equal(2, renderer.Requests.Count); // No intermediate pages were decoded.
        await model.GoToBoundaryAsync(false); Assert.Equal(0, model.PageIndex);
        model.Clear(); await model.GoToPageAsync("2"); Assert.Null(model.Frame); Assert.Equal(3, renderer.Requests.Count);
    }

    [Fact]
    public async Task SupersededSelectionCannotPublishEvenWhenRendererIgnoresCancellation()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        var task = model.SelectDocumentAsync(new(1), Details(10));
        Assert.True(model.IsBusy); model.Clear(); renderer.Pending.SetResult(Frame); await task;
        Assert.Null(model.Frame); Assert.False(model.IsBusy); Assert.Equal(0, model.PageIndex);
    }

    [Fact]
    public async Task PreviewScaleUsesSourceGeometryAndDoesNotDecodeOrAlterFrame()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer
        { Current = Frame with { SourceGeometry = new(1000, 2000, "Pixels", 0, 0) } };
        await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        await model.SelectDocumentAsync(new(1), Details(10));
        var original = model.Frame;
        var fitted = model.CalculateDisplayLayout(new(400, 300))!;
        Assert.Equal(400, fitted.Width); Assert.Equal(800, fitted.Height);
        await model.ZoomAsync(1);
        Assert.Equal(.5, model.DisplayScale, 8);
        Assert.True(model.SetDisplayPercent("25,5%", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")));
        Assert.Equal(255, model.CalculateDisplayLayout(new(400, 300))!.Width, 8);
        Assert.False(model.SetDisplayPercent("NaN", System.Globalization.CultureInfo.InvariantCulture));
        Assert.False(model.SetDisplayPercent("0%", System.Globalization.CultureInfo.InvariantCulture));
        Assert.False(model.SetDisplayPercent("10001%", System.Globalization.CultureInfo.InvariantCulture));
        model.SetDisplayMode(EditorDisplayMode.FitPage);
        var whole = model.CalculateDisplayLayout(new(400, 300))!;
        Assert.Equal(150, whole.Width); Assert.Equal(300, whole.Height);
        Assert.Same(original, model.Frame); Assert.Single(renderer.Requests); Assert.Equal(1600, model.Resolution);
    }
    [Fact]
    public async Task PdfPercentageUsesSharedLegacyPdfGridAndViewRotation()
    {
        var catalog = new Catalog(); await using var renderer = new Renderer
        { Current = Frame with { SourceGeometry = new(612, 792, "PdfPoints", 0, 1) } };
        await using var model = new PreviewViewModel(UseCase(catalog, renderer));
        await model.SelectDocumentAsync(new(1), Details(10));
        Assert.True(model.SetDisplayScale(1));
        var grid = StampGeometry.PdfPageSpace(612, 792);
        var layout = model.CalculateDisplayLayout(new(400, 300))!;
        Assert.Equal(grid.Height, layout.Width); Assert.Equal(grid.Width, layout.Height);
        Assert.Single(renderer.Requests);
    }
    private sealed class Catalog : IDocumentImageCatalog
    {
        internal int Calls; internal bool Visible = true;
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken cancellationToken)
        { Calls++; return Task.FromResult<DocumentImage?>(Visible ? new(1, documentId, "PDF", 3, ["C:\\fixture"], 1) : null); }
    }
    private sealed class Renderer : IImagePageRenderer
    {
        internal readonly List<(int Page, int Rotation)> Requests = []; internal bool Error;
        internal TaskCompletionSource<PageFrame>? Pending;
        internal PageFrame Current = Frame;
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken cancellationToken)
        { Requests.Add((pageIndex, quarterTurns)); return Error ? Task.FromException<PageFrame>(new PreviewException("Synthetic safe error")) : Pending?.Task ?? Task.FromResult(Current); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
