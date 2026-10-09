using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.Printing;

/// <summary>Archive producer authority/lifetime boundaries; fakes prove contracts, not native printer or SQL acceptance.</summary>
public sealed class ArchivePrintPreparationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EmailOrDownloadRightsNeverOpenPrintSource(int mask)
    {
        var ports = new Ports { Mask = mask };
        var refusal = await Assert.ThrowsAsync<DeliveryRefusalException>(() => ports.OpenAsync());
        Assert.Equal(DeliveryIssue.Denied, refusal.Issue); Assert.Equal(0, ports.Opens); Assert.Equal(0, ports.Audits);
    }

    [Fact]
    public async Task PrintOnlyRightsPrepareExactOrderedPagesWithOriginalSingleImageAudit()
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var request = Request(source);
        var prepared = Assert.IsAssignableFrom<IPreparedRasterPrint>(await source.PrepareAsync(request, default));
        Assert.Same(request, prepared.Request); Assert.Equal(1, ports.Audits);
        Assert.Equal((22, "fixture-machine", "fixture-printer", ""), ports.LastAudit);
        Assert.Equal(source.Selection.Items[0].Editing!.Pages.Select(page => page.Id), prepared.OrderedPageIds);
        var page = await prepared.RenderAsync(1, 96, 96, default);
        Assert.Equal(prepared.OrderedPageIds[1], page.PageId); Assert.Equal(25.4, page.WidthMillimetres, 5);
        Assert.Equal(50.8, page.HeightMillimetres, 5); Assert.Equal(1, ports.RenderedIndex);
        Assert.Equal(0, ports.DownloadAudits); Assert.True(ports.RightsReads >= 4);
        await prepared.ReleaseAsync(default); await prepared.ReleaseAsync(default);
    }

    [Fact]
    public async Task PreviewUsesActualLandscapeSurfaceAndDoesNotCreateAuditOrJob()
    {
        var ports = new Ports(); ports.Lease.Pages = [new(192, 96, 96, 96, EditingCoordinateSpace.Pixels)]; ports.Image = ports.Image with { Pages = 1 };
        await using var source = await ports.OpenAsync(); var request = Request(source);
        var frame = await source.PreviewAsync(request, source.Selection.Items[0].Editing!.Pages[0].Id, default);
        Assert.Equal(PrintOrientation.Landscape, ports.LastOrientation); Assert.True(frame.Width > frame.Height);
        Assert.Equal(0, ports.Audits); Assert.Equal(0, ports.DownloadAudits);
    }

    [Theory]
    [InlineData("rights")]
    [InlineData("metadata")]
    [InlineData("properties")]
    [InlineData("seal")]
    public async Task ChangedCapturedAuthorityCannotPrepareOrAudit(string change)
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var request = Request(source);
        switch (change)
        {
            case "rights": ports.Mask = 3; break;
            case "metadata": ports.Image = ports.Image with { ModifiedBy = 9 }; break;
            case "properties": ports.Property = ports.Property with { Values = ports.Property.Values with { Description = "changed" } }; break;
            case "seal": ports.Sealed = false; break;
        }
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request, default));
        Assert.Equal(0, ports.Audits); Assert.Equal(0, ports.Renders);
    }

    [Fact]
    public async Task MutatingPageCaptureOrActorCannotSubstituteAnotherSource()
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var request = Request(source);
        var forged = request with { Selection = request.Selection with { Items = [request.Selection.Items[0] with { SelectedPageIds = [Guid.NewGuid()] }] } };
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(forged, default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request with { ActorId = 99 }, default));
        Assert.Equal(0, ports.Audits);
    }

    [Fact]
    public async Task DisabledSubmissionAndUnavailableQueueDoNotWriteAudit()
    {
        var ports = new Ports(); await using (var disabled = await ports.OpenAsync(false))
            Assert.Equal(DeliveryIssue.Unavailable, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () =>
                await disabled.PrepareAsync(Request(disabled), default))).Issue);
        ports.Lease = new(); ports.Queues = [];
        await using var source = await ports.OpenAsync();
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(Request(source), default));
        Assert.Equal(0, ports.Audits);
    }

    [Fact]
    public async Task ExcessiveDriverResolutionRefusesBeforeAuditWithoutDownsampling()
    {
        var ports = new Ports(); ports.Lease.Pages = [new(2000, 2000, 72, 72, EditingCoordinateSpace.Pixels)]; ports.Image = ports.Image with { Pages = 1 };
        ports.Dpi = 600; await using var source = await ports.OpenAsync();
        var refusal = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(Request(source), default));
        Assert.Equal(DeliveryIssue.Capacity, refusal.Issue); Assert.Equal(0, ports.Audits); Assert.Equal(0, ports.Renders);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulOrLostAuditReplyCannotRepeatSameIntent(bool lost)
    {
        var ports = new Ports { LoseAuditReply = lost }; await using var source = await ports.OpenAsync(); var request = Request(source);
        if (lost) await Assert.ThrowsAsync<IOException>(async () => await source.PrepareAsync(request, default));
        else await (await source.PrepareAsync(request, default)).ReleaseAsync(default);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request, default));
        Assert.Equal(1, ports.Audits);
    }

    [Fact]
    public async Task RevocationDuringRenderCannotReturnPreviewPixels()
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var request = Request(source);
        ports.DuringRender = () => ports.Mask = 0;
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PreviewAsync(request,
            source.Selection.Items[0].Editing!.Pages[0].Id, default));
        Assert.Equal(1, ports.Renders); Assert.Equal(0, ports.Audits);
    }

    [Fact]
    public async Task CloseRetainsBorrowUntilDeliveryReleaseAndThenDisposesExactlyOnce()
    {
        var ports = new Ports(); var source = await ports.OpenAsync(); var request = Request(source);
        var prepared = await source.PrepareAsync(request, default);
        Assert.Equal(DeliveryIssue.CleanupFailed, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.DisposeAsync())).Issue);
        Assert.Equal(0, ports.Lease.Disposals);
        await prepared.ReleaseAsync(default); await source.DisposeAsync(); await source.DisposeAsync();
        Assert.Equal(1, ports.Lease.Disposals);
        Assert.Equal(OutputFactsReadStatus.Unavailable, (await source.ReadFactsAsync(request, default)).Status);
    }

    [Fact]
    public async Task CaptureChangeAfterSourceOpenReleasesOnlyOwnedHold()
    {
        var ports = new Ports(); ports.AfterOpen = () => ports.Property = ports.Property with { Values = ports.Property.Values with { Description = "changed" } };
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => ports.OpenAsync());
        Assert.Equal(1, ports.Lease.Disposals); Assert.Equal(0, ports.Audits);
    }

    private static PrintRequest Request(ArchivePrintPreparation source) => new(Guid.NewGuid(), 1, "fixture-printer", 1,
        PrintOrientation.Auto, PrintScale.Fit, new(0, 0, 0, 0), true, [], source.Selection);

    private sealed class Lease : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid();
        internal ImmutableArray<EditingPageGeometry> Pages = [new(96, 192, 96, 96, EditingCoordinateSpace.Pixels), new(96, 192, 96, 96, EditingCoordinateSpace.Pixels)];
        public ImmutableArray<EditingPageGeometry> NativePages => Pages;
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Tiff;
        public long Bytes => 100;
        public string Sha256 => new('A', 64);
        internal int Disposals;
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }

    private sealed class Ports : IEditingArtifactProvider, IEditingArtifactRenderer, IEditingArtifactCacheValidator,
        IDocumentPropertyStore, IDocumentContentReader, IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector,
        IArchiveDownloadAuditWriter, IPrintBusinessAudit, IPrinterCatalog
    {
        internal Lease Lease = new();
        internal DocumentPropertySnapshot Property = DocumentPropertyRulesTests.Snapshot();
        internal DocumentImageMetadata Image = new(22, 1, DocumentPropertyRulesTests.Audit, 1,
            DocumentPropertyRulesTests.Audit, 1, 0, DocumentPropertyRulesTests.Audit, 1, "TIF", 2, 100, null, "");
        internal int Mask = 4, Opens, Audits, DownloadAudits, Renders, RenderedIndex = -1, RightsReads, Dpi = 96;
        internal bool Sealed = true, LoseAuditReply;
        internal Action? AfterOpen, DuringRender;
        internal (int Image, string Machine, string Printer, string Reason) LastAudit;
        internal PrintOrientation LastOrientation;
        internal ImmutableArray<string> Queues = ["fixture-printer"];
        internal Task<ArchivePrintPreparation> OpenAsync(bool enabled = true) => ArchivePrintPreparation.OpenAsync(this, this, this,
            this, new(this, NullLogger<DocumentPropertyService>.Instance), new(this, this, this, NullLogger<DocumentReleaseAdmission>.Instance),
            new DocumentNodeContext(1), Image, this, this, 1, "fixture-machine", enabled, default);
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Opens++; AfterOpen?.Invoke(); return Task.FromResult<IEditingArtifactLease>(Lease); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(Sealed); }
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations,
            EditingAnnotationView annotationView, int maxWidth, int maxHeight, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Assert.Same(Lease, source); Renders++; RenderedIndex = page.SourcePageIndex;
            DuringRender?.Invoke(); return Task.FromResult(new PageFrame(1, 16, 16, new byte[16 * 16 * 4], 0));
        }
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentPropertySnapshot?>(Property); }
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentContentSnapshot?>(new(documentId, Image.ImageId, false, [Image])); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int page, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); RightsReads++; return Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(Mask))); }
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { DownloadAudits++; throw new InvalidOperationException("Print cannot call Download audit."); }
        public ValueTask<int> CreateAsync(int imageId, string machine, string printer, string reason, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Audits++; LastAudit = (imageId, machine, printer, reason);
            if (LoseAuditReply) throw new IOException("Synthetic lost audit reply."); return ValueTask.FromResult(77);
        }
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(Queues); }
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastOrientation = orientation;
            return ValueTask.FromResult(orientation == PrintOrientation.Landscape
                ? new PrintSurface(1122, 794, 0, 0, 1122, 794, Dpi, Dpi) : new(794, 1122, 0, 0, 794, 1122, Dpi, Dpi));
        }
    }
}
