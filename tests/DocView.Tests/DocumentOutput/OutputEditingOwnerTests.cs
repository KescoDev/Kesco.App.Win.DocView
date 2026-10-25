using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

public sealed class OutputEditingOwnerTests
{
    [Fact]
    public async Task LocalPrivateEditorCanCaptureExactEditedSubsetWithoutCheckpointOrArchiveAuthority()
    {
        var ports = new Ports(); var source = new Lease(); bool current = true;
        var owner = await OutputEditingOwner.OpenAsync(source, null, Guid.NewGuid(), () => current, ports, ports, ports, ports,
            NullLogger<DocumentEditingSession>.Instance, default);
        EditingOutputCopyCapture? capture = null;
        try
        {
            Assert.Null(owner.Archive);
            var initial = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            var rotated = (await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[1].Id], 1), default)).State!.Graph;
            var result = await owner.ExecuteAsync(new CaptureEditingOutputCopy(rotated.Revision, [initial.Pages[1].Id]), default);
            Assert.Equal(EditingRequestOutcome.Unchanged, result.Outcome);
            capture = Assert.IsType<EditingOutputCopyCapture>(result.OutputCopy);
            Assert.True(capture.IsCurrent); Assert.True(result.State!.Graph.IsDirty);
            Assert.Equal(rotated.Revision, result.State.Graph.Revision);
            Assert.Equal(1, ports.OutputPrepares); Assert.Equal(0, ports.SourceOpens);
            var selected = Assert.Single(ports.PreparedGraph!.Pages);
            Assert.Equal(initial.Pages[1].Id, selected.Id); Assert.Equal(1, selected.SourcePageIndex);
            Assert.Equal(1, selected.Transform.QuarterTurns);
            Assert.Equal(new EditingPageGeometry(96, 64, 96, 96, EditingCoordinateSpace.Pixels), Assert.Single(capture.Artifact.NativePages));
            Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new PrepareEditingOutput(rotated.Revision), default)).Outcome);
            var unchanged = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            Assert.True(unchanged.IsDirty); Assert.Equal(rotated.Revision, unchanged.Revision);
            current = false;
            Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new CaptureEditingOutputCopy(rotated.Revision, [selected.Id]), default)).Outcome);
            Assert.Equal(1, ports.OutputPrepares);
        }
        finally { if (capture is not null) await capture.DisposeAsync(); await owner.DisposeAsync(); await source.DisposeAsync(); }
        Assert.Equal(1, ports.Output!.Disposals); Assert.Equal(1, source.Disposals);
    }

    [Fact]
    public async Task LocalPrivateCaptureRejectsStaleRevisionWithoutPreparingLatestGraph()
    {
        var ports = new Ports(); var source = new Lease();
        var owner = await OutputEditingOwner.OpenAsync(source, null, Guid.NewGuid(), () => true, ports, ports, ports, ports,
            NullLogger<DocumentEditingSession>.Instance, default);
        try
        {
            var original = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            var edited = (await owner.ExecuteAsync(new RotateEditingPages([original.Pages[1].Id], 1), default)).State!.Graph;
            var stale = await owner.ExecuteAsync(new CaptureEditingOutputCopy(original.Revision, [original.Pages[1].Id]), default);
            Assert.Equal(EditingRequestOutcome.StateChanged, stale.Outcome); Assert.Null(stale.OutputCopy);
            Assert.Equal(0, ports.OutputPrepares); Assert.Equal(edited.Revision, stale.State!.Graph.Revision); Assert.True(stale.State.Graph.IsDirty);
        }
        finally { await owner.DisposeAsync(); await source.DisposeAsync(); }
    }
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
            Assert.True(unchanged.IsDirty); Assert.Equal(0, ports.OutputPrepares);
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
        public ImmutableArray<EditingPageGeometry> NativePages { get; init; } = [new(64, 96, 96, 96, EditingCoordinateSpace.Pixels), new(64, 96, 96, 96, EditingCoordinateSpace.Pixels)];
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Tiff;
        public long Bytes => 64;
        public string Sha256 => new('A', 64);
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
    private sealed class Ports : IEditingArtifactProvider, IEditingArtifactRenderer, IEditingArtifactAnnotationReader, IEditingAnnotationAuthorReader, IEditingArtifactOutputPreparer
    {
        internal int SourceOpens, OutputPrepares;
        internal DocumentEditingSnapshot? PreparedGraph;
        internal Lease? Output;
        public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, CancellationToken token)
        {
            OutputPrepares++; PreparedGraph = graph;
            Output = new Lease { NativePages = graph.Pages.Select(page => EditingOutputGeometryPolicy.For(page, graph.Format)).ToImmutableArray() };
            return Task.FromResult<IEditingArtifactLease>(Output);
        }
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { SourceOpens++; throw new InvalidOperationException("Output graph must use its admitted immutable source"); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new InvalidOperationException("Forbidden import");
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
            int maxWidth, int maxHeight, CancellationToken token) => throw new InvalidOperationException("No rendering in this authority test");
        public Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token) => Task.FromResult(new EditingAnnotationInspection([]));
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(7, "Synthetic"));
    }
}
