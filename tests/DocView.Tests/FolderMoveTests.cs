using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FolderMoveTests
{
    [Theory]
    [InlineData(null, 1, 11, 0)]
    [InlineData(10, 2, 11, 0)]
    [InlineData(10, 1, 10, 0)]
    [InlineData(10, 1, null, 1)]
    [InlineData(10, 1, 11, 99)]
    public async Task InvalidIdentitiesNeverReachProvider(int? source, int owner, int? target, int kind)
    {
        var provider = new Mover();
        await Assert.ThrowsAsync<ArgumentException>(() => UseCase(provider).MoveAsync(new(new(1, source), new(owner, target), (FolderMoveKind)kind), default));
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task CandidatesExcludeEntireSubtreeAndOtherOwnersAndCancelDoesNotWrite()
    {
        var child = new FolderNode(new(1, 12), "child", [], true);
        var source = new FolderNode(new(1, 10), "source", [child], true);
        var root = new FolderNode(new(1), "root", [source, new(new(1, 11), "target", [], true)], true);
        var provider = new Mover();
        await using var controller = new FolderMoveController(source, [root, new(new(2), "foreign", [], true)], UseCase(provider));
        Assert.Equal(new[] { new WorkFolderKey(1), new(1, 11) }, controller.Destinations.Select(x => x.Key));
        Assert.False(controller.CanMoveTo(child.Key, FolderMoveKind.Into));
        Assert.False(controller.CanMoveTo(root.Key, FolderMoveKind.Before));
        await controller.ConfirmAsync(child.Key, FolderMoveKind.Into);
        Assert.NotEmpty(controller.Error); Assert.False(controller.RequiresRefresh); Assert.Equal(0, provider.Calls);
        Assert.Throws<ArgumentException>(() => new FolderMoveController(root, [root], UseCase(provider)));
        Assert.Throws<ArgumentException>(() => new FolderMoveController(new(new(2, 10), "read-only", []), [root], UseCase(provider)));
    }

    [Fact]
    public async Task RepeatedSubmissionAndCloseObserveOneWriteAndRetainLateCommit()
    {
        var provider = new Mover { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = Controller(provider);
        var first = controller.ConfirmAsync(new(1, 11), FolderMoveKind.Into);
        Assert.Same(first, controller.ConfirmAsync(new(1), FolderMoveKind.Into));
        var close = controller.DisposeAsync().AsTask(); Assert.Same(close, controller.DisposeAsync().AsTask());
        Assert.True(provider.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        provider.Completion.SetResult(new(new(1, 10), 11, "source", 5));
        await first; await close; Assert.Equal(1, provider.Calls); Assert.True(controller.IsComplete);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownOrRejectedWriteRequiresRefreshAndNeverRetries(bool failure)
    {
        var provider = new Mover { Unavailable = !failure, Failure = failure ? new FolderWriteException("opaque") : null };
        await using var controller = Controller(provider);
        await controller.ConfirmAsync(new(1, 11), FolderMoveKind.Into); await controller.ConfirmAsync(new(1, 11), FolderMoveKind.Into);
        Assert.True(controller.RequiresRefresh); Assert.NotEmpty(controller.Error); Assert.False(controller.IsComplete); Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task DeadlineAndPrecancelledCallsDoNotPublishSuccess()
    {
        var provider = new Mover { WaitForCancellation = true };
        var useCase = new FolderMover(provider, NullLogger<FolderMover>.Instance, TimeSpan.FromMilliseconds(30));
        var move = new FolderMove(new(1, 10), new(1, 11), FolderMoveKind.Into);
        await Assert.ThrowsAsync<TimeoutException>(() => useCase.MoveAsync(move, default));
        Assert.True(provider.Token.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => useCase.MoveAsync(move, new(true)));
        Assert.Equal(1, provider.Calls);
    }

    [Theory]
    [InlineData(2, 10, 11)]
    [InlineData(1, 12, 11)]
    [InlineData(1, 10, 10)]
    [InlineData(1, 10, null)]
    public async Task WrongReceiptNeverAppearsAsConfirmed(int owner, int id, int? parent)
    {
        var provider = new Mover { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        provider.Completion.SetResult(new(new(owner, id), parent, "source", 1));
        await Assert.ThrowsAsync<InvalidDataException>(() => UseCase(provider).MoveAsync(new(new(1, 10), new(1, 11), FolderMoveKind.Into), default));
    }

    [Fact]
    public async Task CapturedMoveRetainsDescendantsDocumentsAndSelectsMovedSourceAfterNavigation()
    {
        var simulation = new SimulatedArchiveReader(); var child = (await simulation.CreateAsync(new(1, 10), "child", default))!;
        await using var archive = new ArchiveViewModel(new(simulation, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, null, null, mover: UseCase(simulation));
        await archive.RefreshAsync(); Assert.False(controller.CanMove);
        await archive.SelectFolderAsync(archive.Folders[0].Children[0]);
        var operation = controller.BeginMove(); Assert.False(controller.CanMove);
        Assert.Throws<InvalidOperationException>(() => controller.BeginMove());
        await archive.SelectFolderAsync(archive.Folders[0].Children[1]);
        await operation.ConfirmAsync(new(1, 11), FolderMoveKind.Into); await controller.CompleteAsync(operation);
        Assert.Equal(new WorkFolderKey(1, 10), archive.SelectedFolder!.Key);
        Assert.Equal(child.Key, Assert.Single(archive.SelectedFolder.Children).Key);
        Assert.Equal(new WorkFolderKey(1, 11), Assert.Single(archive.Folders[0].Children).Key);
        Assert.Equal(100, archive.Documents.Count); Assert.Null(controller.ActiveEditor);
        Assert.Null(await simulation.MoveAsync(new(new(1, 11), child.Key, FolderMoveKind.Into), default));
        Assert.Null(await simulation.MoveAsync(new(new(1, 10), new(1, int.MaxValue), FolderMoveKind.Into), default));
    }

    [Fact]
    public async Task SimulationPreservesSameParentOrderAndSupportsBeforeAncestorAndRootReorder()
    {
        var simulation = new SimulatedArchiveReader();
        var a = (await simulation.CreateAsync(new(1, 10), "a", default))!;
        var b = (await simulation.CreateAsync(new(1, 10), "b", default))!;
        Assert.Equal(a, await simulation.MoveAsync(new(a.Key, new(1, 10), FolderMoveKind.Into), default));
        await simulation.MoveAsync(new(b.Key, a.Key, FolderMoveKind.Before), default);
        var folders = (await simulation.GetWorkspaceAsync(default)).Folders;
        Assert.Equal(new[] { b.Key, a.Key }, folders.Where(x => x.ParentId == 10).OrderBy(x => x.SortOrder).Select(x => x.Key));
        var moved = await simulation.MoveAsync(new(a.Key, new(1, 10), FolderMoveKind.Before), default); Assert.Null(moved!.ParentId);
        await simulation.MoveAsync(new(a.Key, new(1), FolderMoveKind.Into), default);
        folders = (await simulation.GetWorkspaceAsync(default)).Folders;
        Assert.Equal(a.Key, folders.Where(x => x.ParentId is null).MaxBy(x => x.SortOrder)!.Key);
        var added = await simulation.CreateAsync(new(1), "last", default);
        Assert.True(added!.SortOrder > folders.Max(x => x.SortOrder));
    }

    [Fact]
    public async Task LostCommitRefreshesActualHierarchyWithoutRepeatingMove()
    {
        var simulation = new SimulatedArchiveReader(); var provider = new LostResponse(simulation);
        await using var archive = new ArchiveViewModel(new(simulation, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, null, null, mover: UseCase(provider));
        await archive.RefreshAsync(); await archive.SelectFolderAsync(archive.Folders[0].Children[0]);
        var operation = controller.BeginMove(); await operation.ConfirmAsync(new(1, 11), FolderMoveKind.Into);
        await operation.ConfirmAsync(new(1), FolderMoveKind.Into); await controller.CompleteAsync(operation);
        Assert.True(operation.RequiresRefresh); Assert.Equal(1, provider.Calls);
        Assert.Equal(new WorkFolderKey(1, 10), Assert.Single(Assert.Single(archive.Folders[0].Children).Children).Key);
    }

    private static FolderMover UseCase(IFolderMover provider) => new(provider, NullLogger<FolderMover>.Instance);
    private static FolderMoveController Controller(IFolderMover provider)
    {
        var source = new FolderNode(new(1, 10), "source", [], true);
        return new(source, [new(new(1), "root", [source, new(new(1, 11), "target", [], true)], true)], UseCase(provider));
    }
    private sealed class LostResponse(SimulatedArchiveReader simulation) : IFolderMover
    {
        internal int Calls;
        public async Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken token)
        { Calls++; await simulation.MoveAsync(move, token); throw new FolderWriteException("lost"); }
    }
    private sealed class Mover : IFolderMover
    {
        internal int Calls; internal CancellationToken Token; internal bool Unavailable, WaitForCancellation;
        internal Exception? Failure; internal TaskCompletionSource<WorkFolder?>? Completion;
        public async Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken token)
        {
            Calls++; Token = token;
            if (Failure is not null) throw Failure;
            if (WaitForCancellation) await Task.Delay(Timeout.Infinite, token);
            return Unavailable ? null : Completion is null ? new(move.Source, move.Destination.FolderId, "source", 1) : await Completion.Task;
        }
    }
}
