using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentMenuWorkAdmission60Tests
{
    [Fact]
    public async Task RepeatedMenuAndPageObservationsReuseAdmission()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        var store = new Store(async (employee, ids, token) =>
        { Interlocked.Increment(ref reads); entered.SetResult(); await release.Task; return State(employee, ids); });
        await using var owner = new DocumentMenuWorkAdmission60(new(store, NullLogger<WorkBatchService>.Instance));
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.Changed += (_, _) => { if (owner.Membership(119) is not null) ready.TrySetResult(); };
        owner.Select(1, [119, 120]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(owner.Membership(119));
        owner.Select(1, [120, 119]); release.SetResult();
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
        for (int i = 0; i < 100; i++) { owner.Select(1, [119, 120]); Assert.True(owner.Membership(119)); }
        Assert.Equal(1, reads); Assert.Null(owner.Membership(999));
    }

    [Fact]
    public async Task SupersededUncooperativeReadCannotPublishOldMembership()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new Store(async (employee, ids, token) =>
        { if (ids.Contains(119)) { entered.SetResult(); await release.Task; } return State(employee, ids); });
        await using var owner = new DocumentMenuWorkAdmission60(new(store, NullLogger<WorkBatchService>.Instance));
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.Changed += (_, _) => { if (owner.Membership(200) is not null) ready.TrySetResult(); };
        owner.Select(1, [119]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        owner.Select(1, [200]); Assert.Null(owner.Membership(119)); release.SetResult();
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(owner.Membership(119)); Assert.True(owner.Membership(200));
    }

    private static WorkBatchSnapshot State(int employee, IReadOnlyList<int> ids) => new(
        ids.Select(id => new DocumentWorkState(id, "Document", employee, [new(id, new(employee, null))])).ToArray(), []);

    private sealed class Store(Func<int, IReadOnlyList<int>, CancellationToken, Task<WorkBatchSnapshot?>> read) : IWorkBatchStore
    {
        public Task<WorkBatchSnapshot?> ReadBatchAsync(int employeeId, IReadOnlyList<int> documentIds, CancellationToken token) => read(employeeId, documentIds, token);
        public Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken token) => throw new NotSupportedException();
        public Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token) => throw new NotSupportedException();
    }
}
