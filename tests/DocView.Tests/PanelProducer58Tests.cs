using System.Collections.Concurrent;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Database activity")]
public sealed class PanelProducer58Tests
{
    [Fact]
    public async Task PreviewTwoOwnersAndLateCleanupKeepExactCapturedPanel()
    {
        var events = new ConcurrentQueue<DatabaseActivityChange>();
        using var observe = DatabaseActivity.ObserveChanges(e => { events.Enqueue(e); return Task.CompletedTask; });
        var renderer = new BlockingRenderer();
        await using var first = new PreviewViewModel(new DocumentPreview(new Images(), renderer, NullLogger<DocumentPreview>.Instance));
        await using var second = new PreviewViewModel(new DocumentPreview(new Images(), renderer, NullLogger<DocumentPreview>.Instance));
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), unrelated = Guid.NewGuid();
        using var bindA = DatabaseActivity.BindPanel(first, "Content", a);
        using var bindB = DatabaseActivity.BindPanel(second, "Content", b);
        using var outside = DatabaseActivity.RoutePanel(unrelated);
        var pending = first.SelectDocumentAsync(new(1), new(1, "fixture", "PDF", "", null, "", 0, 1, default, default));
        await renderer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await second.SelectDocumentAsync(new(1), new(2, "fixture", "PDF", "", null, "", 0, 2, default, default));
        first.Clear(); renderer.Release.TrySetResult(); await pending;
        Assert.Null(first.Frame); Assert.NotNull(second.Frame); Assert.Equal(unrelated, DatabaseActivity.CurrentPanelOwner);
        Assert.Equal(0, DatabaseActivity.ActiveCount);
        foreach (var entry in events.Where(e => e.Entering))
            Assert.Contains(events, e => !e.Entering && e.ScopeId == entry.ScopeId && e.PanelOwner == entry.PanelOwner);
        Assert.Contains(events, e => e.Entering && e.PanelOwner == a);
        Assert.Contains(events, e => e.Entering && e.PanelOwner == b);
        Assert.DoesNotContain(events, e => e.PanelOwner == unrelated);
    }
    [Fact]
    public async Task ThumbnailPumpOverridesEnqueueCallerAndRestoresIt()
    {
        var fixture = new DocumentViewerContentTests.Fixture();
        Guid panel = Guid.NewGuid(), outside = Guid.NewGuid(); var captured = new List<Guid?>();
        fixture.Render.BeforeReturn = _ => { captured.Add(DatabaseActivity.CurrentPanelOwner); return Task.CompletedTask; };
        await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog);
        using var binding = DatabaseActivity.BindPanel(thumbnails, "Thumbnails", panel);
        using var parent = DatabaseActivity.RoutePanel(outside);
        await thumbnails.PrepareImageAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(), default);
        await thumbnails.SetViewportAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(), [0, 1]);
        Assert.NotEmpty(captured); Assert.All(captured, owner => Assert.Equal(panel, owner));
        Assert.Equal(outside, DatabaseActivity.CurrentPanelOwner);
    }
    [Fact]
    public async Task EditorActorRestoresEachQueuedOwnerAndClearsBackgroundRoute()
    {
        var fixture = new EditingFixture(); await using var session = await fixture.OpenAsync();
        var state = await EditingFixture.State(session); var owners = new List<Guid?>();
        fixture.BeforeRender = async _ => { owners.Add(DatabaseActivity.CurrentPanelOwner); using var sql = await DatabaseActivity.EnterAsync(); };
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(); Task<EditingRequestResult> first, second;
        using (DatabaseActivity.RoutePanel(a)) first = session.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 240, 320), default);
        using (DatabaseActivity.RoutePanel(b)) second = session.ExecuteAsync(new RenderEditingPage(state.Pages[1].Id, state.Revision, 240, 320), default);
        await Task.WhenAll(first, second);
        await session.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 250, 330), default);
        Assert.Equal(new Guid?[] { a, b, null }, owners); Assert.Null(DatabaseActivity.CurrentPanelOwner); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }
    [Theory]
    [InlineData("https://forms.example.test/form")]
    [InlineData("https://forms.example.test/form?marker=A%2BB+text")]
    [InlineData("https://forms.example.test/form#section")]
    [InlineData("https://forms.example.test/form?marker=A%2BB+text#section")]
    public void FragmentLegacyBuilderPassesBothEngineRoutesWithoutChangingUri(string template)
    {
        var origins = new HashSet<string> { "https://forms.example.test" };
        foreach (bool main in new[] { true, false })
        {
            var uri = new ElectronicFormNavigationPolicy().Resolve(new(new(42, 7, true, true, template), Guid.Empty, main, true, null, origins));
            foreach (string engine in new[] { "Legacy", "Chromium" })
            {
                var route = BrowserCompatibilityConfiguration.Parse("https://forms.example.test=" + engine, origins);
                Assert.Equal(engine, route.EngineForDocument(uri).ToString());
                Assert.Equal(new Uri(ElectronicFormUrl57Tests.Legacy(template, 42, Guid.Empty, true, true)), uri);
                Assert.DoesNotContain("#", uri.Query); if (template.Contains('#')) Assert.NotEmpty(uri.Fragment);
            }
        }
    }
    [Fact]
    public async Task FormConsumerUsesBoundPreviewBrowserAtResolveAndShow()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        var reader = new FormsReader(); var display = new Display();
        await using var model = new ElectronicFormViewModel(preview,
            new ElectronicFormNavigationService(reader, new ElectronicFormNavigationPolicy(), NullLogger.Instance), display,
            f => f(), new HashSet<string> { "https://forms.example.test" }, null, true, NullLogger.Instance);
        Guid owner = Guid.NewGuid(); using var binding = DatabaseActivity.BindPanel(preview, "Browser", owner);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1));
        await display.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(owner, reader.Owner); Assert.Equal(owner, display.Owner); Assert.Null(DatabaseActivity.CurrentPanelOwner);
    }
    private sealed class FormsReader : IElectronicFormReader
    {
        internal Guid? Owner;
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { Owner = DatabaseActivity.CurrentPanelOwner; return Task.FromResult<ElectronicFormMetadata?>(new(1, 1, true, true, "https://forms.example.test/form")); }
    }
    private sealed class Display : IElectronicFormDisplay
    {
        public event Action<ElectronicFormDisplayState>? StateChanged;
        internal Guid? Owner; internal readonly TaskCompletionSource Loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task ShowAsync(Uri address, CancellationToken token)
        { Owner = DatabaseActivity.CurrentPanelOwner; StateChanged?.Invoke(ElectronicFormDisplayState.Loaded); Loaded.TrySetResult(); return Task.CompletedTask; }
        public Task ClearAsync(CancellationToken token) => Task.CompletedTask;
    }
    private sealed class Images : IDocumentImageCatalog
    {
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int document, int page, CancellationToken token)
            => Task.FromResult<DocumentImage?>(new(document, document, "PDF", 3, ["fixture://source"], 0));
    }
    private sealed class BlockingRenderer : IImagePageRenderer
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token)
        {
            using var sql = await DatabaseActivity.EnterAsync();
            if (image.DocumentId == 1) { Entered.TrySetResult(); await Release.Task; }
            return new(3, 1, 1, [0, 0, 0, 255], 0);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
