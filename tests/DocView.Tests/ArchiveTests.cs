using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ArchiveTests
{
    [Fact]
    public void RootUsesNullAndRejectsInvalidIdentities()
    {
        Assert.Null(new WorkFolderKey(1).FolderId);
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkFolderKey(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkFolderKey(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageRequest(int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageRequest(size: 201));
    }

    [Fact]
    public void HierarchyRejectsCyclesOrParentsBelongingToAnotherEmployee()
    {
        Assert.Throws<InvalidDataException>(() => WorkspaceRules.Validate(new([new(1, "one")],
            [new(new(1, 1), 2, "a", 1), new(new(1, 2), 1, "b", 2)])));
        Assert.Throws<InvalidDataException>(() => WorkspaceRules.Validate(new([new(1, "one"), new(2, "two")],
            [new(new(1, 1), 2, "a", 1), new(new(2, 2), null, "b", 2)])));
    }

    [Fact]
    public void HierarchyAcceptsChildrenBeforeTheirParentWithoutReorderingOrHidingThem()
    {
        WorkspaceRules.Validate(new([new(1, "one")], [new(new(1, 2), 1, "child", 2), new(new(1, 1), null, "parent", 1)]));
    }

    [Fact]
    public async Task DemoPagesDoNotRepeatRowsAndUnknownOwnerGetsNoData()
    {
        var reader = new SimulatedArchiveReader();
        var first = await reader.GetDocumentsAsync(new(1), new(), default);
        var second = await reader.GetDocumentsAsync(new(1), new(100), default);
        Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore);
        Assert.Equal(25, second.Items.Count); Assert.False(second.HasMore);
        Assert.Empty(first.Items.Select(x => x.DocumentId).Intersect(second.Items.Select(x => x.DocumentId)));
        Assert.Empty((await reader.GetDocumentsAsync(new(99), new(), default)).Items);
        Assert.Null(await reader.GetDocumentAsync(new(99), 1001, default));
    }

    [Fact]
    public async Task MetadataSelectionAndEmptyFolderClearPreviousCardWithoutMarkingRead()
    {
        var reader = new SimulatedArchiveReader();
        await using var model = new ArchiveViewModel(new(reader, NullLogger<ArchiveBrowser>.Instance));
        await model.RefreshAsync();
        var first = model.Documents[0];
        Assert.False(first.IsRead);
        await model.SelectDocumentAsync(first);
        Assert.Equal(first.DocumentId, model.Details!.DocumentId);
        Assert.False(model.Documents[0].IsRead);
        await model.SelectFolderAsync(model.Folders[0].Children.Single(x => x.Key.FolderId == 11));
        Assert.Empty(model.Documents); Assert.Null(model.Details); Assert.False(model.HasMore);
        Assert.Equal("В папке нет документов.", model.Status);
    }

    [Fact]
    public async Task SupersededProviderCompletionCannotApplyAndConcurrencyStaysOne()
    {
        await using var slot = new LatestOperation();
        var firstReady = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var applied = new List<int>();
        bool secondStarted = false;
        var first = slot.RunAsync(_ => { started.SetResult(); return firstReady.Task; }, applied.Add, e => throw e, _ => { });
        await started.Task;
        var second = slot.RunAsync(_ => { secondStarted = true; return Task.FromResult(2); }, applied.Add, e => throw e, _ => { });
        Assert.False(secondStarted);
        firstReady.SetResult(1);
        await Task.WhenAll(first, second);
        Assert.Equal([2], applied);
    }

    [Fact]
    public async Task QueuedSupersededRequestNeverCallsProvider()
    {
        await using var slot = new LatestOperation();
        var finish = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = slot.RunAsync(_ => finish.Task, _ => { }, e => throw e, _ => { });
        bool obsoleteCalled = false;
        var obsolete = slot.RunAsync(_ => { obsoleteCalled = true; return Task.FromResult(2); }, _ => { }, e => throw e, _ => { });
        int result = 0;
        var last = slot.RunAsync(_ => Task.FromResult(3), x => result = x, e => throw e, _ => { });
        finish.SetResult(1);
        await Task.WhenAll(first, obsolete, last);
        Assert.False(obsoleteCalled); Assert.Equal(3, result);
    }

    [Fact]
    public async Task CancellationDoesNotReportAnErrorOrApplyAResult()
    {
        await using var slot = new LatestOperation();
        bool applied = false, failed = false, busy = false;
        var request = slot.RunAsync(async token => { await Task.Delay(Timeout.Infinite, token); return 1; },
            _ => applied = true, _ => failed = true, x => busy = x);
        slot.Cancel(); await request;
        Assert.False(applied); Assert.False(failed); Assert.False(busy);
    }

    [Fact]
    public async Task ShutdownCancelsAndObservesPendingRead()
    {
        var slot = new LatestOperation();
        var read = slot.RunAsync(async token => { await Task.Delay(Timeout.Infinite, token); return 1; }, _ => { }, e => throw e, _ => { });
        await slot.DisposeAsync(); await read;
        await Assert.ThrowsAsync<ObjectDisposedException>(() => slot.RunAsync(_ => Task.FromResult(1), _ => { }, _ => { }, _ => { }));
    }

    [Fact]
    public async Task UseCaseSeparatesCallerCancellationFromDependencyDeadline()
    {
        var reader = new HangingReader();
        var browser = new ArchiveBrowser(reader, NullLogger<ArchiveBrowser>.Instance, TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAsync<TimeoutException>(() => browser.LoadWorkspaceAsync(default));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.LoadWorkspaceAsync(cancelled.Token));
    }

    private sealed class HangingReader : IArchiveReader
    {
        public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken token) { await Task.Delay(Timeout.Infinite, token); return new([], []); }
        public Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int id, CancellationToken token) => throw new NotSupportedException();
    }
}
