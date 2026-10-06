using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentViewerContentTests;

namespace DocView.Tests;

/// <summary>Exercises the shared allocation budget with deterministic blocked decoders, independent of native codec speed.</summary>
public sealed class DocumentSessionBudgetTests
{
    [Fact]
    public async Task TwoDecodersAcrossOriginsRemainActiveWhenQueuedRequestIsCancelled()
    {
        var fixture = new Fixture();
        var budget = new DecodeProbe();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => new ProbeRenderer(budget), NullLogger<DocumentContentCatalog>.Instance);
        await using var work = await registry.AcquireAsync(new(Scope, 1), default);
        await using var node = await registry.AcquireAsync(new(new DocumentNodeContext(1), 1), default);
        var first = work.Content.RenderAsync(Scope, Image(), 0, 100, 100, 0, work.Lifetime);
        var second = node.Content.RenderAsync(node.Key.Context, Image(), 1, 100, 100, 0, node.Lifetime);
        try
        {
            await budget.BothEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            using var cancel = new CancellationTokenSource();
            var queued = work.Content.RenderAsync(Scope, Image(), 2, 100, 100, 0, cancel.Token);
            Assert.Equal(2, budget.Calls);
            Assert.False(queued.IsCompleted);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            Assert.Equal(2, budget.Calls);
        }
        finally { budget.Release.TrySetResult(); }
        await Task.WhenAll(first, second);
        await work.Content.RenderAsync(Scope, Image(), 2, 100, 100, 0, work.Lifetime);
        Assert.Equal(3, budget.Calls);
        Assert.Equal(0, budget.Active);
        Assert.Equal(2, budget.MaximumActive);
    }

    [Fact]
    public async Task LeaseAndSessionLimitsRecoverOnlyAfterOwnedRelease()
    {
        var fixture = new Fixture();
        var renderers = new List<Renderer>();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => { var renderer = new Renderer(); renderers.Add(renderer); return renderer; },
            NullLogger<DocumentContentCatalog>.Instance, maximumSessions: 1, maximumLeases: 2);
        var first = await registry.AcquireAsync(new(Scope, 1), default);
        var second = await registry.AcquireAsync(new(Scope, 1), default);
        try
        {
            await Assert.ThrowsAsync<DocumentContentException>(() => registry.AcquireAsync(new(Scope, 1), default));
            await Assert.ThrowsAsync<DocumentContentException>(() => registry.AcquireAsync(new(Scope, 2), default));
            Assert.Single(renderers);
            await first.DisposeAsync();
            await using var replacement = await registry.AcquireAsync(new(Scope, 1), default);
            Assert.Same(second.Content, replacement.Content);
            Assert.Equal(0, renderers[0].Disposals);
        }
        finally { await first.DisposeAsync(); await second.DisposeAsync(); }
        Assert.Equal(1, renderers[0].Disposals);
        await using var other = await registry.AcquireAsync(new(Scope, 2), default);
        Assert.Equal(2, renderers.Count);
    }

    [Fact]
    public async Task ShutdownCancelsActiveAndQueuedRendersAndRefusesNewLeases()
    {
        var fixture = new Fixture();
        var budget = new DecodeProbe();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => new ProbeRenderer(budget), NullLogger<DocumentContentCatalog>.Instance, maximumActiveDecoders: 1);
        await using var lease = await registry.AcquireAsync(new(Scope, 1), default);
        var active = lease.Content.RenderAsync(Scope, Image(), 0, 100, 100, 0, lease.Lifetime);
        await budget.FirstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var queued = lease.Content.RenderAsync(Scope, Image(), 1, 100, 100, 0, lease.Lifetime);
        await registry.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.True(lease.Lifetime.IsCancellationRequested);
        Assert.Equal(1, budget.Calls);
        Assert.Equal(0, budget.Active);
        Assert.Equal(1, budget.Disposals);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => registry.AcquireAsync(new(Scope, 1), default));
        await registry.DisposeAsync();
        Assert.Equal(1, budget.Disposals);
    }

    private sealed class DecodeProbe
    {
        internal readonly TaskCompletionSource FirstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource BothEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Calls, Active, MaximumActive, Disposals;
    }

    /// <summary>Waits cooperatively until released; disposal joins in-flight tasks as the real process adapter must.</summary>
    private sealed class ProbeRenderer(DecodeProbe probe) : IImagePageRenderer
    {
        private readonly List<Task<PageFrame>> operations = [];
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        {
            var task = DecodeAsync(image, token); operations.Add(task); return task;
        }
        private async Task<PageFrame> DecodeAsync(DocumentImage image, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Interlocked.Increment(ref probe.Calls);
            int active = Interlocked.Increment(ref probe.Active);
            probe.MaximumActive = Math.Max(probe.MaximumActive, active);
            probe.FirstEntered.TrySetResult();
            if (active == 2) probe.BothEntered.TrySetResult();
            try { await probe.Release.Task.WaitAsync(token); return new(image.DeclaredPages, 1, 1, [0, 0, 0, 255], 0); }
            finally { Interlocked.Decrement(ref probe.Active); }
        }
        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref probe.Disposals);
            try { await Task.WhenAll(operations); } catch (OperationCanceledException) { }
        }
    }
}
