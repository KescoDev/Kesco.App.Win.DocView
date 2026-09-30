using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FolderDeleteTests
{
    [Fact]
    public async Task RootsAndReadOnlyTargetsAreRejectedAndDecliningNeverWrites()
    {
        var provider = new Deleter(); var useCase = UseCase(provider);
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.DeleteAsync(new(1), default));
        Assert.Throws<ArgumentException>(() => new FolderDeleteController(new(new(1), "root", [], true), useCase));
        Assert.Throws<ArgumentException>(() => new FolderDeleteController(new(new(2, 10), "foreign", []), useCase));
        var confirmation = new FolderDeleteController(new(new(1, 10), "own", [], true), useCase);
        await confirmation.DisposeAsync(); Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task RepeatedConfirmationSharesOneTaskAndCloseRetainsConfirmedCommit()
    {
        var provider = new Deleter { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = new FolderDeleteController(new(new(1, 10), "captured", [], true), UseCase(provider));
        var first = controller.ConfirmAsync(); Assert.Same(first, controller.ConfirmAsync()); Assert.Equal(1, provider.Calls);
        var close = controller.DisposeAsync().AsTask(); Assert.Same(close, controller.DisposeAsync().AsTask());
        Assert.True(provider.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        provider.Completion.SetResult(new(new(1, 10), new(1), 2, 3));
        await first; await close; Assert.True(controller.IsComplete); Assert.False(controller.RequiresRefresh);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingTargetOrUnknownCommitBlocksRetryUntilRefresh(bool failure)
    {
        var provider = new Deleter { Unavailable = !failure, Failure = failure ? new FolderWriteException("opaque") : null };
        await using var controller = new FolderDeleteController(new(new(1, 10), "own", [], true), UseCase(provider));
        await controller.ConfirmAsync(); await controller.ConfirmAsync();
        Assert.True(controller.RequiresRefresh); Assert.False(controller.IsComplete); Assert.NotEmpty(controller.Error); Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task DeadlineCancelsProviderAndPrecancelledInputDoesNotWrite()
    {
        var provider = new Deleter { WaitForCancellation = true };
        var useCase = new FolderDeleter(provider, NullLogger<FolderDeleter>.Instance, TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAsync<TimeoutException>(() => useCase.DeleteAsync(new(1, 10), default));
        Assert.True(provider.Token.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => useCase.DeleteAsync(new(1, 10), new(true)));
        Assert.Equal(1, provider.Calls);
    }

    [Theory]
    [InlineData(2, 10, 1, null, 1, 0)]
    [InlineData(1, 10, 2, null, 1, 0)]
    [InlineData(1, 10, 1, 10, 1, 0)]
    [InlineData(1, 10, 1, null, 0, 0)]
    [InlineData(1, 10, 1, null, 1, -1)]
    public async Task InvalidCommittedResultCannotBeApplied(int owner, int id, int parentOwner, int? parentId, int folders, int memberships)
    {
        var provider = new Deleter { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        provider.Completion.SetResult(new(new(owner, id), new(parentOwner, parentId), folders, memberships));
        await Assert.ThrowsAsync<InvalidDataException>(() => UseCase(provider).DeleteAsync(new(1, 10), default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CapturedSubtreeIsRemovedAndSelectionUsesParentOrUnrelatedCurrentFolder(bool navigateElsewhere)
    {
        var simulation = new SimulatedArchiveReader(); var child = await simulation.CreateAsync(new(1, 10), "child", default);
        await using var archive = new ArchiveViewModel(new(simulation, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, null, null, UseCase(simulation));
        await archive.RefreshAsync(); Assert.False(controller.CanDelete);
        await archive.SelectFolderAsync(archive.Folders[0].Children[0]); await archive.SelectDocumentAsync(archive.Documents[0]);
        Assert.NotNull(archive.Details);
        var operation = controller.BeginDelete(); Assert.False(controller.CanDelete);
        Assert.Throws<InvalidOperationException>(() => controller.BeginDelete());
        var next = navigateElsewhere ? archive.Folders[0].Children[1] : archive.Folders[0].Children[0].Children[0];
        await archive.SelectFolderAsync(next);
        await operation.ConfirmAsync(); Assert.Equal(2, operation.Result!.DeletedFolders); Assert.Equal(125, operation.Result.RemovedWorkItems);
        await controller.CompleteAsync(operation);
        Assert.Equal(navigateElsewhere ? new WorkFolderKey(1, 11) : new(1), archive.SelectedFolder!.Key);
        Assert.Single(archive.Folders[0].Children); Assert.Null(archive.Details);
        Assert.Empty((await simulation.GetDocumentsAsync(new(1, 10), new(), default)).Items);
        Assert.Null(await simulation.GetDocumentAsync(new(1, 10), 1001, default));
        Assert.Equal(100, (await simulation.GetDocumentsAsync(new(1), new(), default)).Items.Count); // Archive/root references survive.
        Assert.Null(await simulation.DeleteAsync(child!.Key, default));
        Assert.Null(await simulation.DeleteAsync(new(2, 11), default)); Assert.Null(await simulation.DeleteAsync(new(1), default));
    }

    [Fact]
    public async Task LostCommitResponseRefreshesWithoutRepeatingDelete()
    {
        var simulation = new SimulatedArchiveReader(); var provider = new LostResponse(simulation);
        await using var archive = new ArchiveViewModel(new(simulation, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, null, null, UseCase(provider));
        await archive.RefreshAsync(); await archive.SelectFolderAsync(archive.Folders[0].Children[0]);
        var operation = controller.BeginDelete(); await operation.ConfirmAsync(); await operation.ConfirmAsync();
        Assert.True(operation.RequiresRefresh); await controller.CompleteAsync(operation);
        Assert.Single(archive.Folders[0].Children); Assert.Equal(1, provider.Calls); Assert.Null(controller.ActiveEditor);
    }

    private static FolderDeleter UseCase(IFolderDeleter provider) => new(provider, NullLogger<FolderDeleter>.Instance);
    private sealed class LostResponse(SimulatedArchiveReader simulation) : IFolderDeleter
    {
        internal int Calls;
        public async Task<FolderDeletion?> DeleteAsync(WorkFolderKey key, CancellationToken token)
        { Calls++; await simulation.DeleteAsync(key, token); throw new FolderWriteException("lost"); }
    }
    private sealed class Deleter : IFolderDeleter
    {
        internal int Calls; internal CancellationToken Token; internal bool Unavailable, WaitForCancellation;
        internal Exception? Failure; internal TaskCompletionSource<FolderDeletion?>? Completion;
        public async Task<FolderDeletion?> DeleteAsync(WorkFolderKey folder, CancellationToken token)
        {
            Calls++; Token = token;
            if (Failure is not null) throw Failure;
            if (WaitForCancellation) await Task.Delay(Timeout.Infinite, token);
            return Unavailable ? null : Completion is null ? new(folder, new(folder.EmployeeId), 1, 0) : await Completion.Task;
        }
    }
}
