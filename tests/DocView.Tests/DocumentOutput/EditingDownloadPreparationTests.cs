using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class EditingDownloadPreparationTests
{
    [Fact]
    public async Task CancellationAfterPhysicalPreparationRetainsCandidateForOwnedCleanup()
    {
        var fixture = new EditingFixture();
        await using var registry = new DocumentEditingOwnerRegistry(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var service = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content,
            NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await service.ReadAsync(fixture.Origin, fixture.Image, default)).Access!;
        await using var preparation = new EditingDownloadPreparation(new(owner.DraftId, graph.Revision, baseline), new(graph.Format, [], []));
        using var cancellation = new CancellationTokenSource();
        fixture.AfterOutputPrepared = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<Exception>(() => preparation.PrepareAsync(registry, cancellation.Token));
        Assert.Equal(2, fixture.Leases.Count);
        Assert.False(fixture.Leases[1].Disposed);
        await preparation.DisposeAsync();
        Assert.True(fixture.Leases[1].Disposed); Assert.False(fixture.Leases[0].Disposed);
        Assert.Equal(1, fixture.Leases[1].Disposals);
        Assert.Equal(EditingRequestOutcome.Closed, (await registry.CloseAsync(key, graph.Revision, true, default)).Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactDirtyRevisionTransfersIndependentSubsetWithoutResettingDraft(bool stale)
    {
        var fixture = new EditingFixture();
        await using var registry = new DocumentEditingOwnerRegistry(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var changed = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default)).State!.Graph;
        var service = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content,
            NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await service.ReadAsync(fixture.Origin, fixture.Image, default)).Access!;
        await using var preparation = new EditingDownloadPreparation(new(owner.DraftId, stale ? graph.Revision : changed.Revision, baseline),
            new(changed.Format, [changed.Pages[0].Id], []));
        if (stale)
        {
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => preparation.PrepareAsync(registry, default));
            Assert.Single(fixture.Leases);
        }
        else
        {
            var output = await preparation.PrepareAsync(registry, default);
            Assert.Single(output.NativePages);
            Assert.Equal(EditingOutputGeometryPolicy.For(changed.Pages[0], changed.Format), output.NativePages[0]);
            Assert.NotSame(fixture.Leases[0], output);
            await Assert.ThrowsAsync<InvalidOperationException>(() => preparation.PrepareAsync(registry, default));
            await preparation.DisposeAsync();
            Assert.True(((EditingFixture.Lease)output).Disposed);
        }
        var after = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.True(after.IsDirty); Assert.Equal(changed.Revision, after.Revision);
        Assert.False(fixture.Leases[0].Disposed);
        Assert.Equal(EditingRequestOutcome.Closed, (await registry.CloseAsync(key, after.Revision, true, default)).Outcome);
    }
}
