using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Found-set algebra, atomic publication and cancellation contracts independent of WPF/SQL.</summary>
public sealed class FoundSearchTests
{
    private static SimulatedFoundSearchStore Store(Func<CancellationToken, Task>? hook = null) =>
        new(Enumerable.Range(1, 205).Select(id => new FoundDocument(id, "synthetic", "type", "", null)), hook);
    private static FoundSearchService Service(IFoundSearchStore store, TimeSpan? timeout = null) => new(store, NullLogger<FoundSearchService>.Instance, timeout);

    [Fact]
    public void RequestCapturesAndDeduplicatesIdentitiesAndRejectsInvalidTypedInput()
    {
        int[] ids = [1, 2, 1]; var request = new FoundIdSearch(ids, FoundSearchMode.Replace); ids[0] = 99;
        Assert.Equal([1, 2], request.DocumentIds);
        Assert.Throws<ArgumentException>(() => new FoundIdSearch([], FoundSearchMode.Replace));
        Assert.Throws<ArgumentException>(() => new FoundIdSearch([0], FoundSearchMode.Replace));
        Assert.Throws<ArgumentException>(() => new FoundIdSearch(new int[10001], FoundSearchMode.Replace));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FoundIdSearch([1], (FoundSearchMode)9));
    }
    [Fact]
    public async Task ReplaceIntersectAndAddPreserveLegacySetSemanticsAndDeduplicate()
    {
        var service = Service(Store());
        Assert.Equal(3, (await service.SearchAsync(new([1, 2, 3, 1, 999], FoundSearchMode.Replace), default))!.Count);
        Assert.Equal(4, (await service.SearchAsync(new([3, 4], FoundSearchMode.Add), default))!.Count);
        Assert.Equal(2, (await service.SearchAsync(new([2, 4, 5], FoundSearchMode.Intersect), default))!.Count);
        Assert.Equal([2, 4], (await service.ReadAsync(new(), default)).Items.Select(x => x.DocumentId));
        Assert.Equal(0, (await service.SearchAsync(new([999], FoundSearchMode.Replace), default))!.Count);
        Assert.Empty((await service.ReadAsync(new(), default)).Items);
    }
    [Fact]
    public async Task FailedOrCancelledReplacementRetainsOldSet()
    {
        bool fail = false; using var cancel = new CancellationTokenSource();
        var service = Service(Store(token => { if (fail) throw new IOException("test"); if (token == default) throw new Exception(); return Task.CompletedTask; }));
        await service.SearchAsync(new([1], FoundSearchMode.Replace), default); fail = true;
        await Assert.ThrowsAsync<IOException>(() => service.SearchAsync(new([2], FoundSearchMode.Replace), default));
        Assert.Equal(1, Assert.Single((await service.ReadAsync(new(), default)).Items).DocumentId);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchAsync(new([3], FoundSearchMode.Replace), cancel.Token));
        Assert.Equal(1, Assert.Single((await service.ReadAsync(new(), default)).Items).DocumentId);
    }
    [Fact]
    public async Task CancellationAtCommitBoundaryDoesNotPublishReplacement()
    {
        using var cancel = new CancellationTokenSource(); bool cancelNow = false;
        var service = Service(Store(_ => { if (cancelNow) cancel.Cancel(); return Task.CompletedTask; }));
        await service.SearchAsync(new([1], FoundSearchMode.Replace), default); cancelNow = true;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchAsync(new([2], FoundSearchMode.Replace), cancel.Token));
        Assert.Equal(1, Assert.Single((await service.ReadAsync(new(), default)).Items).DocumentId);
    }
    [Fact]
    public async Task ReadUsesBoundedPagesAndIndependentOperatorsHaveIndependentSets()
    {
        var first = Service(Store()); var second = Service(Store());
        await first.SearchAsync(new(Enumerable.Range(1, 205).ToArray(), FoundSearchMode.Replace), default);
        var page = await first.ReadAsync(new(), default); Assert.Equal(100, page.Items.Count); Assert.True(page.HasMore);
        page = await first.ReadAsync(new(200), default); Assert.Equal(5, page.Items.Count); Assert.False(page.HasMore);
        Assert.Empty((await second.ReadAsync(new(), default)).Items);
    }
    [Fact]
    public async Task ConcurrentAddsSerializeWithoutLostUpdates()
    {
        var store = Store();
        await Task.WhenAll(Enumerable.Range(1, 50).Select(id => store.SearchAsync(new([id], FoundSearchMode.Add), default)));
        Assert.Equal(50, (await store.ReadAsync(new(), default)).Items.Count);
    }
    [Fact]
    public async Task DependencyDeadlineCancelsAndDoesNotRetry()
    {
        int calls = 0;
        var service = Service(Store(async ct => { calls++; await Task.Delay(Timeout.Infinite, ct); }), TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAsync<TimeoutException>(() => service.SearchAsync(new([1], FoundSearchMode.Replace), default));
        Assert.Equal(1, calls);
    }
}
