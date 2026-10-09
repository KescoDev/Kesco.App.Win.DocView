using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Real portable editor/host over explicitly synthetic page metadata; no archive bytes or native copy write is claimed.</summary>
internal sealed class CopySourceProof : IAsyncDisposable, IDocumentPropertyStore, IEditingArtifactProvider, IEditingArtifactRenderer,
    IEditingArtifactOutputPreparer, IEditingArtifactAnnotationReader, IEditingAnnotationAuthorReader, IEditingDraftInteraction
{
    private readonly DocumentEditingOwnerRegistry registry;
    private readonly DocumentEditingHostService host;
    private readonly DocumentReadContext origin;
    private readonly DocumentImageMetadata image;
    private readonly SimulatedDocumentContent content;
    internal DocumentEditorViewModel? Editor;
    internal readonly DocumentEditingAccess Access;
    internal CopySourceProof(DocumentReadContext origin, DocumentImageMetadata image, SimulatedDocumentContent content)
    {
        this.origin = origin; this.image = image; this.content = content;
        Access = new(origin, image, new(image.DocumentId, 1, new(10, "Controlled", "1", null, false, ""), null, 1, 1,
            image.SavedAt, image.ModifiedAt, [], [], false, true, 0, DocumentPropertyFields.All));
        var access = new DocumentEditingAccessService(new(this, NullLogger<DocumentPropertyService>.Instance), content, NullLogger<DocumentEditingAccessService>.Instance);
        var factory = new DocumentEditingSessionFactory(access, this, this, this, this, NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance);
        registry = new(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance); host = new(registry, this, NullLogger<DocumentEditingHostService>.Instance);
    }
    internal async Task OpenAsync()
    {
        var lease = await host.AcquireAsync(new(origin, image), default); Editor = new(lease, NullLogger<DocumentEditorViewModel>.Instance);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)); while (!Editor.CanEdit) await Task.Delay(10, deadline.Token);
        Editor.SetSelection([Editor.Pages[0].Id]); await Editor.RotateClockwiseCommand.ExecuteAsync();
        while (!Editor.CanEdit) await Task.Delay(10, deadline.Token);
    }
    public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentPropertySnapshot?>(context == origin && id == image.DocumentId ? Access.Properties : null); }
    public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new InvalidOperationException();
    public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("No metadata write");
    public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token) => Task.FromResult<IEditingArtifactLease>(new Lease(image.Pages));
    public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new InvalidOperationException();
    public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, CancellationToken token) => throw new InvalidOperationException("No native copy bytes in this fixture");
    public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(new PageFrame(image.Pages, 1, 1, [0, 0, 0, 255], 0)); }
    public Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token) => Task.FromResult(new EditingAnnotationInspection([]));
    public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(1, "Controlled"));
    public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    public async ValueTask DisposeAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        if (!(await host.PrepareShutdownAsync(deadline.Token)).Allowed) throw new InvalidOperationException("Owned copy fixture shutdown refused");
        if (Editor is not null) await Editor.DisposeAsync(); await host.DisposeAsync(); await registry.DisposeAsync();
    }
    private sealed class Lease(int count) : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid();
        public ImmutableArray<EditingPageGeometry> NativePages { get; } = Enumerable.Range(0, count).Select(_ => new EditingPageGeometry(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints)).ToImmutableArray();
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Pdf;
        public long Bytes => 1000; public string Sha256 => new('A', 64);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
