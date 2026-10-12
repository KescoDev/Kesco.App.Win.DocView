using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Deterministic B12 ports with real Application authorization/queue and observable borrowed-resource lifetimes.</summary>
internal sealed partial class EditingFixture : IEditingArtifactProvider, IEditingArtifactRenderer, IEditingArtifactOutputPreparer, IEditingThumbnailArtifactRenderer, IEditingArtifactCacheValidator,
    IEditingArtifactAnnotationReader, IEditingAnnotationAuthorReader
{
    internal readonly DocumentPropertyServiceTests.Store Properties = new();
    internal readonly DocumentImageMetadata Image = DocumentViewerContentTests.Image(pages: 2);
    internal readonly DocumentReadContext Origin = new DocumentNodeContext(1);
    internal readonly SimulatedDocumentContent Content = new((_, _, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(true); });
    internal readonly List<Lease> Leases = [];
    internal Func<CancellationToken, Task>? BeforeSource, BeforeImport, BeforeRender;
    internal Func<Task>? AfterRender;
    internal Action? AfterOutputPrepared;
    internal int SourceCalls, RenderCalls, AnnotationCalls;
    internal EditingPage? LastRenderedPage;
    internal bool CacheSourceCurrent, WrongThumbnailAck;
    internal readonly DocumentEditingSessionFactory Factory;

    internal EditingFixture(TimeSpan? timeout = null)
    {
        Content.Set(new(1, 10, false, [Image]));
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(Properties), Content, NullLogger<DocumentEditingAccessService>.Instance);
        Factory = new(access, this, this, this, this, NullLogger<DocumentEditingSessionFactory>.Instance,
            NullLogger<DocumentEditingSession>.Instance, timeout);
    }
    internal async Task<DocumentEditingSession> OpenAsync()
    {
        var opened = await Factory.OpenAsync(Origin, Image, default);
        Assert.Equal(DocumentEditingAvailability.Available, opened.Availability); return Assert.IsType<DocumentEditingSession>(opened.Session);
    }
    internal static async Task<DocumentEditingSnapshot> State(DocumentEditingSession owner) =>
        (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;

    public async Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
    {
        SourceCalls++; var lease = NewLease();
        try { if (BeforeSource is not null) await BeforeSource(token); token.ThrowIfCancellationRequested(); return lease; }
        catch { await lease.DisposeAsync(); throw; }
    }
    public async Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token)
    { if (BeforeImport is not null) await BeforeImport(token); token.ThrowIfCancellationRequested(); return NewLease(); }
    private Lease NewLease() { var lease = new Lease(); Leases.Add(lease); return lease; }
    public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var output = new Lease
        {
            PreferredOutput = graph.Format,
            NativePages = graph.Pages.Where(page => page.IsIncluded)
            .Select(page => EditingOutputGeometryPolicy.For(page, graph.Format)).ToImmutableArray()
        };
        Leases.Add(output); AfterOutputPrepared?.Invoke(); return Task.FromResult<IEditingArtifactLease>(output);
    }
    public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations,
        EditingAnnotationView view, int maxWidth, int maxHeight, CancellationToken token)
    {
        RenderCalls++; LastRenderedPage = page; Assert.False(((Lease)source).Disposed);
        if (BeforeRender is not null) await BeforeRender(token); token.ThrowIfCancellationRequested();
        if (AfterRender is not null) await AfterRender();
        if (StampGrid) return new(source.NativePages.Length, maxWidth, maxHeight, new byte[checked(maxWidth * maxHeight * 4)], 0);
        return new(source.NativePages.Length, 1, 1, [11, 22, 33, 255], 0);
    }
    public Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token)
    { AnnotationCalls++; token.ThrowIfCancellationRequested(); return Task.FromResult(new EditingAnnotationInspection([])); }
    public async Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int width, int height, CancellationToken token)
        => (await RenderAsync(source, page, null, new(), width, height, token)) with { Purpose = WrongThumbnailAck ? PageRenderPurpose.Page : PageRenderPurpose.Thumbnail };
    public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(CacheSourceCurrent); }
    public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult<EditingAnnotationAuthor?>(new(1, "synthetic-author")); }

    internal sealed class Lease : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid();
        public ImmutableArray<EditingPageGeometry> NativePages { get; init; } = [new(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints), new(400, 700, 72, 72, EditingCoordinateSpace.PdfPoints)];
        public EditingOutputFormat PreferredOutput { get; init; } = EditingOutputFormat.Pdf;
        public long Bytes => 1000;
        public string Sha256 => new('A', 64);
        internal bool Disposed; internal int Disposals;
        public ValueTask DisposeAsync() { Disposed = true; Disposals++; return ValueTask.CompletedTask; }
    }
}
