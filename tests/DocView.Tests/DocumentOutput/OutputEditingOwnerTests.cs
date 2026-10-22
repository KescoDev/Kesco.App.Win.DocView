using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

public sealed class OutputEditingOwnerTests
{
    [Fact]
    public async Task PrivateOutputCopyRetainsRealArchiveIdentityWithoutArchiveEditPermissionOrWriteCommands()
    {
        var ports = new Ports(); var lease = new Lease(); var origin = new DocumentNodeContext(11);
        DateTime time = new(2026, 10, 22);
        var image = new DocumentImageMetadata(22, 11, time, 7, time, 7, 0, time, 7, "TIF", 2, 64, null, "");
        var baseline = new DocumentEditingAccess(origin, image, new(11, 7, new(10, "Output copy", "1", null, false, ""), null,
            7, 7, time, time, [], [], false, true, 0, DocumentPropertyFields.None));
        bool current = true;
        var owner = await OutputEditingOwner.OpenAsync(lease, baseline, null, () => current, ports, ports, ports, ports,
            NullLogger<DocumentEditingSession>.Instance, default, new Dictionary<int, int> { [0] = 1 });
        try
        {
            Assert.Same(baseline, owner.Archive); Assert.Equal(DocumentPropertyFields.None, owner.Archive!.Properties.AllowedFields);
            var initial = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            Assert.Equal(1, initial.Pages[0].Transform.QuarterTurns); Assert.False(initial.IsDirty);
            var rotated = await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[1].Id], 1), default);
            Assert.Equal(EditingRequestOutcome.Applied, rotated.Outcome); Assert.Equal(1, rotated.State!.Graph.Pages[1].Transform.QuarterTurns);
            long revision = rotated.State.Graph.Revision;
            foreach (EditingRequest forbidden in new EditingRequest[]
            {
                new DeleteEditingPages([initial.Pages[0].Id]), new FlipEditingPagesHorizontal([initial.Pages[0].Id]),
                new PrepareEditingOutput(revision), new CaptureEditingOutputCopy(revision, [initial.Pages[0].Id]),
                new InsertEditingPages(new(Guid.NewGuid()), [], null)
            }) Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(forbidden, default)).Outcome);
            var unchanged = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            Assert.Equal(revision, unchanged.Revision); Assert.Equal(2, unchanged.Pages.Count(x => x.IsIncluded)); Assert.Equal(0, ports.SourceOpens);
            current = false;
            Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new RevalidateEditing(), default)).Outcome);
        }
        finally { await owner.DisposeAsync(); }
        Assert.Equal(0, lease.Disposals); await lease.DisposeAsync(); Assert.Equal(1, lease.Disposals);
    }
    private sealed class Lease : IEditingArtifactLease
    {
        internal int Disposals;
        public Guid Id { get; } = Guid.NewGuid();
        public ImmutableArray<EditingPageGeometry> NativePages => [new(64, 96, 96, 96, EditingCoordinateSpace.Pixels), new(64, 96, 96, 96, EditingCoordinateSpace.Pixels)];
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Tiff;
        public long Bytes => 64;
        public string Sha256 => new('A', 64);
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
    private sealed class Ports : IEditingArtifactProvider, IEditingArtifactRenderer, IEditingArtifactAnnotationReader, IEditingAnnotationAuthorReader
    {
        internal int SourceOpens;
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { SourceOpens++; throw new InvalidOperationException("Output graph must use its admitted immutable source"); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new InvalidOperationException("Forbidden import");
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
            int maxWidth, int maxHeight, CancellationToken token) => throw new InvalidOperationException("No rendering in this authority test");
        public Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token) => Task.FromResult(new EditingAnnotationInspection([]));
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(7, "Synthetic"));
    }
}
