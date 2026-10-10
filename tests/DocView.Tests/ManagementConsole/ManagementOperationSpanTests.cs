using DocView.Application;

namespace DocView.Tests;

public sealed class ManagementOperationSpanTests
{
    [Fact]
    public async Task NestedMeasuredActionsRetainParentAndRestoreAmbientFlow()
    {
        var recorder = new Recorder(); Guid rootId = Guid.NewGuid();
        using (var root = new ManagementOperationSpan(recorder, "Open", "Pipeline", rootId))
        {
            int value = await ManagementOperationSpan.RunAsync(recorder, "Open", "Read", async () => { await Task.Yield(); return 7; });
            Assert.Equal(7, value); Assert.Equal(rootId, ManagementOperationSpan.CurrentId);
            root.End(OperationOutcome.Success);
        }
        Assert.Null(ManagementOperationSpan.CurrentId);
        var child = recorder.Values.Where(x => x.Stage == "Read").ToArray();
        Assert.Equal(2, child.Length); Assert.All(child, x => Assert.Equal(rootId, x.ParentId));
        Assert.Equal(child[0].OperationId, child[1].OperationId);
        Assert.True(child[1].Elapsed >= child[0].Elapsed);
    }
    [Fact]
    public async Task SubscriberFailureCannotChangeActionOrCancellation()
    {
        var recorder = new Recorder { Throw = true }; int calls = 0;
        Assert.Equal(8, await ManagementOperationSpan.RunAsync(recorder, "Read", "Port", () => { calls++; return Task.FromResult(8); }));
        Assert.Equal(1, calls);
        var original = new OperationCanceledException();
        var returned = await Assert.ThrowsAsync<OperationCanceledException>(() => ManagementOperationSpan.RunAsync<int>(recorder, "Read", "Port", () => throw original));
        Assert.Same(original, returned); Assert.Null(ManagementOperationSpan.CurrentId);
    }
    private sealed class Recorder : IManagementDiagnostics
    {
        internal readonly List<OperationObservation> Values = [];
        internal bool Throw;
        public void PublishOperation(OperationObservation value) { if (Throw) throw new IOException("Fixture"); Values.Add(value); }
        public void PublishSql(SqlCommandObservation value) { }
        public void UiHeartbeat() { }
        public void SetWorkload(int workers, int queuedWork) { }
    }
}
