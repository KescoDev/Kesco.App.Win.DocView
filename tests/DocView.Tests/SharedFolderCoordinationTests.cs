using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Adversarial adapter/concurrency contracts: bounded slots, exact write receipts and no automatic retries.</summary>
public sealed class SharedFolderCoordinationTests
{
    private static SharedFolderKey Folder => new(3, 302);
    private static WorkMembershipChange Change => new(1004, Folder.Membership, true);
    private static SharedFolderService Service(Probe p, TimeSpan? timeout = null) => new(p, p, NullLogger<SharedFolderService>.Instance, timeout);

    [Fact]
    public async Task DeadlineAndCallerCancellationNeverRetryAndLateCommitReceiptSurvives()
    {
        var p = new Probe { Change = async ct => { await Task.Delay(Timeout.Infinite, ct); return null; } };
        await Assert.ThrowsAsync<TimeoutException>(() => Service(p, TimeSpan.FromMilliseconds(30)).ChangeAsync(Folder, [Change], default)); Assert.Equal(1, p.Calls);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(p).ChangeAsync(Folder, [Change], cancelled.Token)); Assert.Equal(1, p.Calls);
        using var late = new CancellationTokenSource(); p.Change = _ => { late.Cancel(); return Task.FromResult<WorkBatchReceipt?>(new(1, 0, 0) { Changes = [Change] }); };
        Assert.Equal(Change, Assert.Single((await Service(p).ChangeAsync(Folder, [Change], late.Token))!.Changes));
    }

    [Fact]
    public async Task DuplicateOwnedCommandSharesTaskAndCloseCancelsDrainsConsumer()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var p = new Probe { Change = async ct => { entered.SetResult(); await Task.Delay(Timeout.Infinite, ct); return null; } };
        var controller = new SharedFolderCommandsViewModel(Service(p), sharedFolder: Folder); await controller.LoadAsync(); var first = controller.ChangeAsync([1004], true); await entered.Task;
        Assert.Same(first, controller.ChangeAsync([1005], true)); await controller.DisposeAsync(); await first; Assert.Equal(1, p.Calls); Assert.False(controller.IsBusy); Assert.True(controller.IsUncertain);
        await controller.DisposeAsync();
    }

    [Fact]
    public async Task MaliciousProviderCannotBroadenSharedScopeOrClaimMessageWrites()
    {
        var p = new Probe { Change = _ => Task.FromResult<WorkBatchReceipt?>(new(1, 0, 0) { Changes = [new(1004, new(3), true)] }) };
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ChangeAsync(Folder, [Change], default));
        p.Change = _ => Task.FromResult<WorkBatchReceipt?>(new(1, 0, 1) { Changes = [Change] }); await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ChangeAsync(Folder, [Change], default));
        p.Change = _ => Task.FromResult<WorkBatchReceipt?>(new(1, 0, 0) { Changes = [Change with { DocumentId = 1005 }] }); await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ChangeAsync(Folder, [Change], default));
    }

    [Fact]
    public async Task InvalidHierarchyAndUnboundedPagesFailBeforePresentationPublication()
    {
        var p = new Probe(); p.Folders = [new(Folder, 302, "cycle", "owner", 1, SharedFolderAccess.FullAccess)]; await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ReadFoldersAsync(default));
        p.Folders = [new(Folder, 999, "missing", "owner", 1, SharedFolderAccess.FullAccess)]; await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ReadFoldersAsync(default));
        p.Folders = [new(Folder, null, "a", "owner", 1, (SharedFolderAccess)2)]; await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ReadFoldersAsync(default));
        p.Page = new(Enumerable.Range(1, 101).Select(i => new WorkDocument(i, i, "", "", "", null, "", null, true, null, "")).ToArray(), false);
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).ReadDocumentsAsync(Folder, new(), default));
    }

    [Fact]
    public async Task IgnoredCancellationCardCannotPublishAfterContextWasCancelled()
    {
        var returned = new TaskCompletionSource<DocumentDetails?>(TaskCreationOptions.RunContinuationsAsynchronously); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var p = new Probe { Card = (_, _) => { entered.SetResult(); return returned.Task; } }; await using var controller = new SharedFoldersViewModel(Service(p)); await controller.ExpandAsync(); await controller.SelectAsync(controller.Root.Children[0]);
        var pending = controller.SelectDocumentAsync(1004); await entered.Task; controller.Cancel(); returned.SetResult(new(1004, "", "", "", null, "", 0, null, default, default)); await pending;
        Assert.Null(controller.Details); Assert.False(controller.IsCardBusy);
    }

    [Fact]
    public async Task InvalidGrantReceiptDoesNotCloseWorkflowAsConfirmed()
    {
        var p = new Probe { GrantsReceipt = new(SharedGrantOutcome.Completed, []) };
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(p).EditGrantsAsync(new(1, 11), [new(2, SharedFolderAccess.FullAccess, null)], default));
        await using var controller = new SharedFolderCommandsViewModel(Service(p), ownerFolder: new(1, 11)); await controller.LoadAsync(); await controller.AddRecipientsAsync([2]); Assert.True(controller.IsUncertain); Assert.Equal(0, controller.CommittedVersion);
    }

    private sealed class Probe : ISharedFolderStore, ISharedGrantStore
    {
        public IReadOnlyList<SharedFolder> Folders { get; set; } = [new(Folder, null, "shared", "owner", 1, SharedFolderAccess.FullAccess)];
        public DocumentPage Page { get; set; } = new([new(1, 1004, "", "", "", null, "", null, true, null, "")], false);
        public Func<int, CancellationToken, Task<DocumentDetails?>> Card { get; set; } = (_, _) => Task.FromResult<DocumentDetails?>(null);
        public Func<CancellationToken, Task<WorkBatchReceipt?>> Change { get; set; } = _ => Task.FromResult<WorkBatchReceipt?>(null);
        public SharedGrantReceipt GrantsReceipt { get; set; } = new(SharedGrantOutcome.Unavailable, []);
        public int Calls;
        public Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token) => Task.FromResult(Folders);
        public Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token) => Task.FromResult<DocumentPage?>(Page);
        public Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token) => Card(documentId, token);
        public Task<WorkBatchReceipt?> ChangeMembershipsAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token) { Calls++; return Change(token); }
        public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token) => Task.FromResult<IReadOnlyList<SharedFolderGrant>?>([]);
        public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token) => Task.FromResult(GrantsReceipt);
    }
}
