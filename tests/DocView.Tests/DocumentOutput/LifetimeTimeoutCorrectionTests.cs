using System.Collections.Concurrent;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Xunit.Abstractions;

namespace DocView.Tests.DocumentOutput;

/// <summary>Direct owned-worker evidence and real local deadline regressions for B14.03-C1, not production integration.</summary>
public sealed class LifetimeTimeoutCorrectionTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("budget")]
    [InlineData("zero")]
    [InlineData("negative")]
    [InlineData("long")]
    [InlineData("infinite")]
    public async Task RepeatedRejectedConstructionCreatesNoOwnedPumpsAndValidDisposeDrainsBoth(string invalid)
    {
        var observations = new ConcurrentQueue<LocalDiskOutputWorkerObservation>();
        var started = OutputFixtures.Signal();
        var starts = 0;
        void Observe(LocalDiskOutputWorkerObservation observation)
        {
            observations.Enqueue(observation);
            if (observation.State == LocalDiskOutputWorkerState.Started && Interlocked.Increment(ref starts) == 2)
                started.TrySetResult();
        }
        var timeout = invalid switch
        {
            "zero" => TimeSpan.Zero,
            "negative" => TimeSpan.FromMilliseconds(-2),
            "long" => TimeSpan.FromMinutes(2) + TimeSpan.FromMilliseconds(1),
            "infinite" => Timeout.InfiniteTimeSpan,
            _ => TimeSpan.FromMinutes(2)
        };
        for (var attempt = 0; attempt < 16; attempt++)
            Assert.Throws<ArgumentException>(() => new LocalDiskOutputPublisher(
                invalid == "budget" ? new(Registrations: 0) : null,
                testOptions: new(timeout, Observe)));
        // Created observes actual Task.Run return synchronously, not the timing of scheduled continuations/GC.
        Assert.Empty(observations);
        var publisher = new LocalDiskOutputPublisher(testOptions: new(WorkerObserver: Observe));
        try
        {
            Assert.Equal(new[] { 0, 1 }, WorkerIds(LocalDiskOutputWorkerState.Created));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { 0, 1 }, WorkerIds(LocalDiskOutputWorkerState.Started));
            Assert.DoesNotContain(observations, item => item.State == LocalDiskOutputWorkerState.Drained);
            Assert.Equal(new(0, 0, 0, 0, 0, 0), publisher.Counters);
        }
        finally { await publisher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)); }
        Assert.Equal(new[] { 0, 1 }, WorkerIds(LocalDiskOutputWorkerState.Drained));
        Assert.Equal(6, observations.Count);
        await publisher.DisposeAsync();
        Assert.Equal(6, observations.Count);
        int[] WorkerIds(LocalDiskOutputWorkerState state) => observations.Where(item => item.State == state)
            .Select(item => item.WorkerId).Order().ToArray();
    }

    [Fact]
    public async Task ThrowingTechnicalObserverCannotRefuseConstructionOrOrphanAPump()
    {
        var observations = new ConcurrentQueue<LocalDiskOutputWorkerObservation>();
        var publisher = new LocalDiskOutputPublisher(testOptions: new(WorkerObserver: observation =>
        {
            observations.Enqueue(observation);
            throw new InvalidOperationException("Synthetic observer failure.");
        }));
        await publisher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        foreach (var state in Enum.GetValues<LocalDiskOutputWorkerState>())
            Assert.Equal(new[] { 0, 1 }, observations.Where(item => item.State == state).Select(item => item.WorkerId).Order().ToArray());
        Assert.Equal(new(0, 0, 0, 0, 0, 0), publisher.Counters);
    }

    [Fact]
    [Trait("Category", "SlowDeadline")]
    public Task DefaultInternalJobDeadlineReleasesFirstItemAndPublishesSecondWhileWholeBatchIsLive() =>
        CheckInternalJobDeadlineAsync(productionDefault: true);

    [Fact]
    public Task ShortTestInternalJobDeadlineUsesTheSamePathAndPermitsTheSecondItem() =>
        CheckInternalJobDeadlineAsync(productionDefault: false);

    private async Task CheckInternalJobDeadlineAsync(bool productionDefault)
    {
        await using var files = new FilesystemFixture();
        var first = OutputFixtures.Local("first"); var second = OutputFixtures.Local("second");
        await files.AddAsync(first, seed: 31); await files.AddAsync(second, seed: 47);
        var firstHash = await FilesystemFixture.HashAsync(files.Sources[first.CapturedFacts.ItemId].Path);
        var stalled = OutputFixtures.Signal();
        CancellationToken stalledToken = default;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk && context.Preparation.Item.ReviewedFacts.ItemId == first.CapturedFacts.ItemId)
            {
                stalledToken = token; stalled.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        }, testOptions: productionDefault ? null : new(JobTimeout: TimeSpan.FromSeconds(1)));
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts(), operationTimeout: TimeSpan.FromMinutes(5));
        using var supervisor = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var elapsed = Stopwatch.StartNew();
        var batch = owner.ExecuteAsync(files.Request(registration.Destination, first, second), supervisor.Token);
        try
        {
            await stalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var result = await batch.WaitAsync(TimeSpan.FromMinutes(3));
            elapsed.Stop();
            Assert.False(supervisor.IsCancellationRequested); Assert.True(stalledToken.IsCancellationRequested);
            Assert.Equal(DiskOutputStatus.Failed, result.Items[0].Publication.Status);
            Assert.Equal(DiskOutputIssue.TimedOut, result.Items[0].Publication.Issue);
            Assert.All(result.Items, item =>
            {
                Assert.Equal(DiskOutputIssue.None, item.WorkflowIssue);
                Assert.Equal(DiskOutputCleanupStatus.Released, item.Cleanup);
            });
            var published = Assert.Single(result.PublishedFiles);
            Assert.Equal(second.CapturedFacts.ItemId, published.ItemId);
            Assert.Equal(DiskOutputStatus.Published, result.Items[1].Publication.Status);
            Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[published.ItemId].Path),
                await FilesystemFixture.HashAsync(files.PublishedPath(published)));
            Assert.Equal(firstHash, await FilesystemFixture.HashAsync(files.Sources[first.CapturedFacts.ItemId].Path));
            Assert.False(File.Exists(Path.Combine(files.Target, "first.bin")));
            Assert.Single(Directory.EnumerateFiles(files.Target));
            Assert.Equal(2, files.HoldsReleased); Assert.Equal(DiskOutputOwnerState.Ready, owner.State);
            files.AssertClean(publisher);
            if (productionDefault) Assert.True(elapsed.Elapsed >= TimeSpan.FromSeconds(110), "Default deadline must remain two minutes.");
            output.WriteLine("Internal deadline={0}; elapsed_ms={1:F3}; first=Failed/TimedOut; second=Published; caller=live; owner=Ready; counters=clean",
                productionDefault ? "production default two minutes" : "explicit one-second test seam", elapsed.Elapsed.TotalMilliseconds);
        }
        finally
        {
            await supervisor.CancelAsync();
            await batch.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    [Theory]
    [InlineData("caller")]
    [InlineData("owner-close")]
    [InlineData("late-internal")]
    public async Task OuterCancellationAndConfirmedRenameKeepTheirOwnOutcomeDespiteTheJobDeadline(string mode)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var reached = OutputFixtures.Signal(); CancellationToken jobToken = default;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, _, token) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk)
            {
                jobToken = token;
                if (mode != "late-internal") { reached.TrySetResult(); await Task.Delay(Timeout.Infinite, token); }
            }
            if (step == LocalDiskOutputStep.Committed && mode == "late-internal")
            {
                Assert.False(token.CanBeCanceled); reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, jobToken);
            }
        }, testOptions: new(JobTimeout: TimeSpan.FromSeconds(1)));
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts(), operationTimeout: TimeSpan.FromMinutes(5));
        using var caller = new CancellationTokenSource(); using var supervisor = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(caller.Token, supervisor.Token);
        var batch = owner.ExecuteAsync(files.Request(registration.Destination, item), operation.Token);
        try
        {
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (mode == "caller") await caller.CancelAsync();
            if (mode == "owner-close") await owner.CloseAsync().WaitAsync(TimeSpan.FromSeconds(10));
            var result = Assert.Single((await batch.WaitAsync(TimeSpan.FromSeconds(10))).Items);
            Assert.Equal(DiskOutputIssue.None, result.WorkflowIssue); Assert.Equal(DiskOutputCleanupStatus.Released, result.Cleanup);
            if (mode == "late-internal")
            {
                Assert.True(jobToken.IsCancellationRequested); Assert.False(caller.IsCancellationRequested);
                Assert.Equal(DiskOutputStatus.Published, result.Publication.Status);
                Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path),
                    await FilesystemFixture.HashAsync(files.PublishedPath(result.Publication.File!)));
            }
            else
            {
                Assert.Equal(DiskOutputStatus.Cancelled, result.Publication.Status);
                Assert.Equal(DiskOutputIssue.Cancelled, result.Publication.Issue);
                Assert.Empty(Directory.EnumerateFiles(files.Target));
            }
            Assert.Equal(mode == "owner-close" ? DiskOutputOwnerState.Closed : DiskOutputOwnerState.Ready, owner.State);
            Assert.False(supervisor.IsCancellationRequested); Assert.Equal(1, files.HoldsReleased); files.AssertClean(publisher);
        }
        finally { await supervisor.CancelAsync(); await batch.WaitAsync(TimeSpan.FromSeconds(30)); }
    }

    [Fact]
    public async Task UnrelatedCancellationExceptionStillFailsStopsAsAProtocolViolation()
    {
        await using var files = new FilesystemFixture(); var first = OutputFixtures.Local("first"); var second = OutputFixtures.Local("second");
        await files.AddAsync(first); await files.AddAsync(second);
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) =>
            step == LocalDiskOutputStep.CopyChunk ? ValueTask.FromException(new OperationCanceledException()) : ValueTask.CompletedTask);
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        using var supervisor = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, first, second), supervisor.Token);
        Assert.False(supervisor.IsCancellationRequested);
        Assert.Equal(DiskOutputStatus.Failed, result.Items[0].Publication.Status);
        Assert.Equal(DiskOutputIssue.ProtocolViolation, result.Items[0].Publication.Issue);
        Assert.Equal(DiskOutputIssue.NotAttempted, result.Items[1].Publication.Issue);
        Assert.Single(files.Acquired); Assert.Equal(1, files.HoldsReleased); Assert.Equal(DiskOutputOwnerState.Ready, owner.State);
        Assert.Empty(Directory.EnumerateFiles(files.Target)); files.AssertClean(publisher);
    }
}
