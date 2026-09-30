using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Message mutation orchestration and mixed legacy-history contracts without SQL/WPF.</summary>
public sealed class MessageReadTests
{
    private static MessageReadService Service(Store store, TimeSpan? timeout = null) => new(store, NullLogger<MessageReadService>.Instance, timeout);
    private sealed class Store : IMessageReadStore
    {
        internal readonly List<(int Employee, int Document, bool Read)> Calls = [];
        internal readonly List<(MessageReadReceipt Receipt, bool Read)> Replays = [];
        internal Func<int, int, bool, CancellationToken, Task<MessageReadReceipt?>>? Write;
        internal int[] Employees = [1, 2];
        internal bool Available = true;
        public Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<int>>(Employees);
        public Task<MessageReadOptions> GetOptionsAsync(CancellationToken token) => Task.FromResult(new MessageReadOptions());
        public Task<MessageReadReceipt?> MarkAsync(int employee, int document, bool read, CancellationToken token)
        { Calls.Add((employee, document, read)); return Write is null ? Task.FromResult<MessageReadReceipt?>(new(employee, document, 10, 20, read)) : Write(employee, document, read, token); }
        public Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken token)
        { Replays.Add((receipt, read)); return Task.FromResult(Available); }
    }
    [Fact]
    public async Task PreservesDocumentOrderAcrossAllEmployeesAndYieldsBeforeNextWrite()
    {
        var store = new Store(); var results = new List<MessageReadReceipt>();
        await foreach (var receipt in Service(store).MarkSelectionAsync([9, 7], true, default))
        { results.Add(receipt); Assert.Equal(results.Count, store.Calls.Count); }
        Assert.Equal(new[] { (1, 9, true), (1, 7, true), (2, 9, true), (2, 7, true) }, store.Calls);
    }
    [Fact]
    public async Task LateConfirmedWriteSurvivesCancellationAndLaterFailurePreservesEarlierReceipt()
    {
        using var cancellation = new CancellationTokenSource(); var store = new Store();
        store.Write = (e, d, read, _) => { cancellation.Cancel(); return Task.FromResult<MessageReadReceipt?>(new(e, d, 10, 20, read)); };
        var results = new List<MessageReadReceipt>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        { await foreach (var receipt in Service(store).MarkSelectionAsync([9, 7], true, cancellation.Token)) results.Add(receipt); });
        Assert.Single(results); Assert.Single(store.Calls);
        store = new Store { Write = (e, d, read, _) => d == 7 ? throw new DocumentWorkException("test") : Task.FromResult<MessageReadReceipt?>(new(e, d, 10, 20, read)) };
        results.Clear();
        var error=await Assert.ThrowsAsync<MessageReadBatchException>(async () => { await foreach (var receipt in Service(store).MarkSelectionAsync([9, 7], true, default)) results.Add(receipt); });
        Assert.Equal(2,results.Count);Assert.Equal(2,error.FailedTuples); Assert.Equal(4, store.Calls.Count);
    }
    [Fact]
    public async Task NoRangeSkipsHistoryAndDeadlineContinuesOtherTuplesWithoutRetry()
    {
        var store = new Store { Write = (_, _, _, _) => Task.FromResult<MessageReadReceipt?>(null) };
        await foreach (var _ in Service(store).MarkSelectionAsync([9], false, default)) Assert.Fail("No-op yielded a receipt");
        Assert.Equal(2, store.Calls.Count); store.Calls.Clear();
        store.Write = async (_, _, _, token) => { await Task.Delay(Timeout.Infinite, token); return null; };
        var error=await Assert.ThrowsAsync<MessageReadBatchException>(async () => { await foreach (var _ in Service(store, TimeSpan.FromMilliseconds(50)).MarkSelectionAsync([9], true, default)) { } });
        Assert.Equal(2,error.FailedTuples);Assert.Equal(new[]{(1,9,true),(2,9,true)},store.Calls);
    }
    [Fact]
    public async Task MixedHistoryReplaysMessageRangeAndWorkIndependentlyAndRetainsUnavailableEntry()
    {
        var store = new Store(); var service = Service(store); var sim = new SimulatedArchiveReader();
        var history = new WorkHistory(new(sim, NullLogger<WorkBatchService>.Instance), messages: service);
        history.RecordAdded(new(1001, new(1, new(1)), false)); var receipt = new MessageReadReceipt(2, 1001, 10, 20, false); history.RecordRead(receipt);
        Assert.Equal(2, await history.ReplayAsync(false, 2, default)); Assert.Equal((receipt, true), Assert.Single(store.Replays));
        Assert.DoesNotContain((await sim.ReadAsync(1001, 1, default))!.Placements, p => p.Folder.FolderId is null);
        Assert.Equal(2, await history.ReplayAsync(true, 2, default)); Assert.Equal((receipt, false), store.Replays[1]);
        store.Available = false; Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Equal(2, history.Undo.Count);
    }
    [Fact]
    public async Task InvalidSelectionEmployeesAndReceiptNeverReachFurtherWrites()
    {
        var store = new Store();
        await Assert.ThrowsAsync<ArgumentException>(async () => { await foreach (var _ in Service(store).MarkSelectionAsync([1, 1], true, default)) { } });
        Assert.Empty(store.Calls); store.Employees = [1, 1];
        await Assert.ThrowsAsync<InvalidDataException>(async () => { await foreach (var _ in Service(store).MarkSelectionAsync([1], true, default)) { } });
        Assert.Empty(store.Calls); store.Employees = [1]; store.Write = (_, _, _, _) => Task.FromResult<MessageReadReceipt?>(new(1, 9, 20, 10, true));
        await Assert.ThrowsAsync<InvalidDataException>(async () => { await foreach (var _ in Service(store).MarkSelectionAsync([9], true, default)) { } });
        Assert.Single(store.Calls);
    }
}
