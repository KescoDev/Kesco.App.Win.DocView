using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FoundSearchControllerTests
{
    private static FoundSearchController Controller(IFoundSearchStore store) => new(new(store, NullLogger<FoundSearchService>.Instance));
    [Fact]
    public async Task ThreeActionsAndPagingUsePersistedSetWithoutRepeatingSearch()
    {
        var store = new SimulatedFoundSearchStore(Enumerable.Range(1, 125).Select(i => new FoundDocument(i, "test", "type", "", null)));
        await using var controller = Controller(store);
        await controller.SearchAsync(string.Join(',', Enumerable.Range(1, 125)), FoundSearchMode.Replace);
        Assert.Equal(125, controller.Receipt!.Count); Assert.Equal(100, controller.Items.Count); Assert.True(controller.HasMore);
        await controller.ChangePageAsync(1); Assert.Equal(100, controller.Offset); Assert.Equal(25, controller.Items.Count);
        await controller.SearchAsync("1,2", FoundSearchMode.Intersect); Assert.Equal(0, controller.Offset); Assert.Equal(2, controller.Items.Count);
        await controller.SearchAsync("3, 2", FoundSearchMode.Add); Assert.Equal(3, controller.Items.Count);
        await controller.SearchAsync("oops", FoundSearchMode.Replace); Assert.Equal(3, controller.Items.Count); Assert.Contains("положительные", controller.Status);
    }
    [Fact]
    public async Task UnknownCommitBlocksAnotherMutationUntilExplicitRefresh()
    {
        var store = new ControlledStore { Fail = true }; await using var controller = Controller(store);
        await controller.SearchAsync("1", FoundSearchMode.Replace);
        Assert.True(controller.RequiresReconciliation); Assert.False(controller.CanSearch);
        await controller.SearchAsync("2", FoundSearchMode.Replace); Assert.Equal(1, store.Calls);
        await controller.RefreshAsync(); Assert.True(controller.CanSearch);
        store.Fail = false; await controller.SearchAsync("2", FoundSearchMode.Replace); Assert.Equal(2, store.Calls);
    }
    [Fact]
    public async Task DuplicateCommandSharesTaskAndCloseObservesLateConfirmedCommit()
    {
        var store = new ControlledStore { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = Controller(store);
        var first = controller.SearchAsync("1", FoundSearchMode.Replace);
        Assert.Same(first, controller.SearchAsync("2", FoundSearchMode.Add));
        var close = controller.DisposeAsync().AsTask(); Assert.True(store.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        store.Pending.SetResult(new(1)); await first; await close;
        Assert.Equal(1, controller.Receipt!.Count); Assert.True(controller.RequiresReconciliation); Assert.Equal(1, store.Calls);
    }
    private sealed class ControlledStore : IFoundSearchStore
    {
        internal bool Fail; internal int Calls; internal CancellationToken Token;
        internal TaskCompletionSource<FoundSearchReceipt?>? Pending;
        public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token)
        {
            Calls++; Token = token;
            if (Fail) throw new FoundSearchException(Guid.NewGuid(), true);
            return Pending?.Task ?? Task.FromResult<FoundSearchReceipt?>(new(1));
        }
        public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(new FoundDocumentPage([], false)); }
        public Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token) =>
            SearchAsync(new([1], request.Mode), token);
    }
}
