using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.DocumentOutput;

public sealed partial class LocalDiskOutputTests
{
    [Fact]
    public async Task RealPublisherCleanupFailureRetainsOneReservationUntilRecoveryAndPreservesPublishedFile()
    {
        await using var files = new FilesystemFixture(); var items = new[] { OutputFixtures.Local(), OutputFixtures.Local() };
        foreach (var item in items) await files.AddAsync(item);
        var fault = true;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) => step == LocalDiskOutputStep.BeforeCleanup && fault ?
            ValueTask.FromException(new DiskOutputFilesystemException(DiskOutputIssue.AccessDenied)) : ValueTask.CompletedTask);
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        try
        {
            var first = await owner.ExecuteAsync(files.Request(registration.Destination, items)); var file = Assert.Single(first.PublishedFiles);
            var hash = await FilesystemFixture.HashAsync(files.PublishedPath(file));
            Assert.Equal(DiskOutputIssue.NotAttempted, first.Items[1].Publication.Issue); Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State);
            Assert.Equal(1, publisher.Counters.ActiveLeases); Assert.Equal(4096, publisher.Counters.ReservedStagingBytes);
            Assert.Equal(DiskOutputIssue.CleanupRequired, (await owner.ExecuteAsync(files.Request(registration.Destination, items[0]))).Items[0].Publication.Issue);
            Assert.Single(files.Acquired); Assert.Equal(1, files.HoldsReleased);
            fault = false; Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State); files.AssertClean(publisher);
            Assert.Equal(hash, await FilesystemFixture.HashAsync(files.PublishedPath(file)));
            Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, items[0]))).PublishedFiles); files.AssertClean(publisher);
        }
        finally { fault = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task RealReadonlyStagingDeletionFailureIsRecoverableWithoutDeletingFinalOrSource()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        string? staging = null; var readonlyFault = true;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, context, _) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk) return ValueTask.FromException(new DiskOutputFilesystemException(DiskOutputIssue.DiskFull));
            if (step == LocalDiskOutputStep.BeforeCleanup && readonlyFault) { staging = context.StagingPath; File.SetAttributes(staging!, FileAttributes.ReadOnly); }
            return ValueTask.CompletedTask;
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        try
        {
            var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
            Assert.Equal(DiskOutputCleanupStatus.Failed, result.Items[0].Cleanup); Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State);
            Assert.True(File.Exists(staging)); readonlyFault = false; File.SetAttributes(staging!, FileAttributes.Normal);
            Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State); files.AssertClean(publisher);
            Assert.True(File.Exists(files.Sources[item.CapturedFacts.ItemId].Path));
        }
        finally { readonlyFault = false; if (staging is not null && File.Exists(staging)) File.SetAttributes(staging, FileAttributes.Normal); await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task ForeignReplacementAtStagingNameIsNeverDeletedByCleanup()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        string? replacement = null; var replace = true;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk) throw new DiskOutputFilesystemException(DiskOutputIssue.DiskFull);
            if (step == LocalDiskOutputStep.BeforeCleanup && replace)
            {
                replacement = context.StagingPath; replace = false;
                File.Move(replacement!, Path.Combine(files.Root, "fixture-relocated-stage"));
                await File.WriteAllTextAsync(replacement!, "foreign replacement", token);
            }
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        try
        {
            Assert.Equal(DiskOutputCleanupStatus.Failed, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Cleanup);
            Assert.Equal("foreign replacement", await File.ReadAllTextAsync(replacement!));
            // Only the fixture removes its injected foreign file; publisher must not do so, even on recovery.
            Assert.Equal(DiskOutputIssue.CleanupRequired, (await owner.RecoverCleanupAsync()).Issue);
            File.Delete(replacement!); Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State); files.AssertClean(publisher);
        }
        finally { replace = false; if (replacement is not null && File.Exists(replacement)) File.Delete(replacement); await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task CompletedArtifactHandleReadsOriginalBytesAfterDescriptorPathIsReplaced()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var sourcePath = files.Sources[item.CapturedFacts.ItemId].Path; var originalHash = await FilesystemFixture.HashAsync(sourcePath);
        files.OnAcquire = _ => { File.Move(sourcePath, sourcePath + ".fixture-original"); File.WriteAllText(sourcePath, "replacement descriptor"); };
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var file = Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, item))).PublishedFiles);
        Assert.Equal(originalHash, await FilesystemFixture.HashAsync(files.PublishedPath(file)));
        Assert.Equal("replacement descriptor", await File.ReadAllTextAsync(sourcePath)); files.AssertClean(publisher);
    }

    [Fact]
    public async Task ConcurrentRegistrationCloseWaitsForTheActivePublicationAndDeniesNewAcquisition()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var entered = OutputFixtures.Signal(); var proceed = OutputFixtures.Signal();
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, _, token) =>
        { if (step == LocalDiskOutputStep.BeforeCommit) { entered.TrySetResult(); await proceed.Task.WaitAsync(token); } });
        var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var batch = owner.ExecuteAsync(files.Request(registration.Destination, item), deadline.Token); Task? close = null;
        try
        {
            await entered.Task.WaitAsync(deadline.Token); close = registration.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
            await using var other = new DiskOutputWorkflow(files, publisher, new FakeFacts());
            Assert.Equal(DiskOutputIssue.DestinationUnavailable, (await other.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue);
            proceed.TrySetResult(); Assert.Single((await batch).PublishedFiles); await close;
            Assert.Equal(0, publisher.Counters.Registrations); files.AssertClean(publisher);
        }
        finally { proceed.TrySetResult(); await batch; await registration.DisposeAsync(); }
    }

    [Theory]
    [InlineData("registration")]
    [InlineData("lease")]
    [InlineData("artifact")]
    [InlineData("probes")]
    public async Task ExplicitBudgetsRejectGrowthAndRemainReusableAfterRelease(string budget)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var limits = budget switch
        {
            "registration" => new LocalDiskOutputLimits(Registrations: 1),
            "lease" => new(ActiveLeases: 1),
            "artifact" => new(ArtifactBytes: 1024),
            _ => new(CollisionProbes: 1)
        };
        await using var publisher = new LocalDiskOutputPublisher(limits); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        if (budget == "registration")
        {
            Assert.Equal(DiskOutputIssue.CapacityExceeded, (await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.RegisterDestinationAsync(files.Target, true))).Issue);
            await registration.DisposeAsync(); await using var next = await publisher.RegisterDestinationAsync(files.Target, true); return;
        }
        if (budget == "lease")
        {
            var request = files.Request(registration.Destination, item);
            var first = await publisher.PrepareAsync(new(request, request.Plan.Items[0]), CancellationToken.None);
            try
            {
                var next = files.Request(registration.Destination, item);
                Assert.Equal(DiskOutputIssue.CapacityExceeded, (await publisher.PrepareAsync(new(next, next.Plan.Items[0]), CancellationToken.None)).Issue);
            }
            finally { await first.Lease!.ReleaseAsync(CancellationToken.None); }
            files.AssertClean(publisher); return;
        }
        if (budget == "probes") await File.WriteAllTextAsync(Path.Combine(files.Target, "sample.bin"), "occupied");
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(budget == "artifact" ? DiskOutputIssue.CapacityExceeded : DiskOutputIssue.CollisionExhausted, result.Items[0].Publication.Issue); files.AssertClean(publisher);
    }

    [Fact]
    public async Task StagingByteBudgetBoundsConcurrentReservations()
    {
        await using var a = new FilesystemFixture(); await using var b = new FilesystemFixture();
        var first = OutputFixtures.Local(); var second = OutputFixtures.Local(); await a.AddAsync(first, 8192); await b.AddAsync(second, 8192);
        var entered = OutputFixtures.Signal(); var proceed = OutputFixtures.Signal();
        await using var publisher = new LocalDiskOutputPublisher(new(ArtifactBytes: 8192, StagingBytes: 8192), async (step, context, token) =>
        { if (step == LocalDiskOutputStep.CopyChunk && context.Preparation.Item.ReviewedFacts.ItemId == first.CapturedFacts.ItemId) { entered.TrySetResult(); await proceed.Task.WaitAsync(token); } });
        await using var registration = await publisher.RegisterDestinationAsync(a.Target, true);
        await using var ownerA = new DiskOutputWorkflow(a, publisher, new FakeFacts()); await using var ownerB = new DiskOutputWorkflow(b, publisher, new FakeFacts());
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var running = ownerA.ExecuteAsync(a.Request(registration.Destination, first), deadline.Token);
        try
        {
            await entered.Task.WaitAsync(deadline.Token); Assert.Equal(8192, publisher.Counters.ReservedStagingBytes);
            Assert.Equal(DiskOutputIssue.CapacityExceeded, (await ownerB.ExecuteAsync(b.Request(registration.Destination, second))).Items[0].Publication.Issue);
            Assert.Equal(8192, publisher.Counters.ReservedStagingBytes); proceed.TrySetResult(); Assert.Single((await running).PublishedFiles); a.AssertClean(publisher);
        }
        finally { proceed.TrySetResult(); await running; }
    }

    [Fact]
    public async Task IndependentWritersRaceWithoutOverwritingEachOthersFinishedBytes()
    {
        const int writers = 4; var ready = OutputFixtures.Signal(); var arrived = 0;
        var scopes = new List<FilesystemFixture>(); var publishers = new List<LocalDiskOutputPublisher>();
        var registrations = new List<LocalDiskOutputRegistration>(); var owners = new List<DiskOutputWorkflow>();
        var tasks = new List<Task<DiskOutputBatchResult>>(); var facts = new List<FakeFacts>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            for (var index = 0; index < writers; index++)
            {
                var files = new FilesystemFixture(); scopes.Add(files); var item = OutputFixtures.Local(); await files.AddAsync(item, 131072, (byte)(index + 3));
                var publisher = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
                { if (step == LocalDiskOutputStep.BeforeCommit && context.Probe == 0) { if (Interlocked.Increment(ref arrived) == writers) ready.TrySetResult(); await ready.Task.WaitAsync(token); } });
                publishers.Add(publisher); var registration = await publisher.RegisterDestinationAsync(scopes[0].Target, true); registrations.Add(registration);
                var current = new FakeFacts(); facts.Add(current); var owner = new DiskOutputWorkflow(files, publisher, current); owners.Add(owner);
                tasks.Add(owner.ExecuteAsync(files.Request(registration.Destination, item), deadline.Token));
            }
            var result = await Task.WhenAll(tasks).WaitAsync(deadline.Token);
            var receipts = result.Select(batch => Assert.Single(batch.PublishedFiles)).ToArray();
            Assert.Equal(writers, receipts.Select(file => file.LogicalFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(writers, receipts.Select(file => file.PublicationId).Distinct().Count()); Assert.True(facts.Sum(value => value.Calls) >= writers * 2 - 1);
            for (var index = 0; index < writers; index++)
                Assert.Equal(await FilesystemFixture.HashAsync(scopes[index].Sources[receipts[index].ItemId].Path),
                    await FilesystemFixture.HashAsync(Path.Combine(scopes[0].Target, receipts[index].LogicalFileName)));
            foreach (var publisher in publishers) scopes[0].AssertClean(publisher);
        }
        finally
        {
            deadline.Cancel(); ready.TrySetResult(); await Task.WhenAll(tasks);
            foreach (var owner in owners) await owner.DisposeAsync(); foreach (var registration in registrations) await registration.DisposeAsync();
            foreach (var publisher in publishers) await publisher.DisposeAsync(); foreach (var files in scopes) await files.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitLocalReconciliationUsesPinnedIdentityAndHashAndNeverReplaysAnUnknownAttempt(bool moveBeforeLoss)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, context, _) =>
        {
            if (step != LocalDiskOutputStep.BeforeCommit) return ValueTask.CompletedTask;
            if (moveBeforeLoss) File.Move(context.StagingPath!, context.CandidatePath!, false);
            return ValueTask.FromException(new DiskOutputFilesystemException(DiskOutputIssue.PublicationUnconfirmed));
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var request = files.Request(registration.Destination, item);
        try
        {
            var result = await owner.ExecuteAsync(request); Assert.Equal(DiskOutputStatus.Unknown, result.Items[0].Publication.Status);
            Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State); Assert.Equal(1, publisher.Counters.UncertainCommits);
            var reconciled = await publisher.ReconcileAsync(request.OperationId, item.CapturedFacts.ItemId);
            Assert.Equal(moveBeforeLoss ? DiskOutputStatus.Published : DiskOutputStatus.Failed, reconciled.Status);
            Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State); files.AssertClean(publisher);
            Assert.Single(files.Acquired); Assert.Equal(DiskOutputStatus.Unknown, result.Items[0].Publication.Status);
            if (moveBeforeLoss) Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path), await FilesystemFixture.HashAsync(files.PublishedPath(reconciled.File!)));
        }
        finally { await publisher.ReconcileAsync(request.OperationId, item.CapturedFacts.ItemId); await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task ExistingJunctionCandidateIsOccupiedAndItsDestinationIsUntouched()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var link = Path.Combine(files.Target, "sample.bin"); var target = Path.Combine(files.Root, "junction-target"); Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "fixture-marker"), "unchanged");
        using var process = new Process { StartInfo = new("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", "New-Item -ItemType Junction -Path '" + link.Replace("'", "''") + "' -Target '" + target.Replace("'", "''") + "' -ErrorAction Stop | Out-Null" }) process.StartInfo.ArgumentList.Add(argument);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        process.Start(); var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(deadline.Token); await Task.WhenAll(stdout, stderr); Assert.Equal(0, process.ExitCode); }
        finally { if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); } }
        try
        {
            await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
            await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
            Assert.Equal("sample_copy_1.bin", Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, item))).PublishedFiles).LogicalFileName);
            Assert.Equal("unchanged", await File.ReadAllTextAsync(Path.Combine(target, "fixture-marker"))); files.AssertClean(publisher);
            await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.RegisterDestinationAsync(link, true));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public async Task ARealReadHandleFailureCannotMasqueradeAsSuccessfulPublication()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        files.OnAcquire = _ => files.LastHandle!.Dispose();
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Empty(result.PublishedFiles); Assert.Equal(DiskOutputIssue.DependencyFailure, result.Items[0].Publication.Issue);
        Assert.Equal(1, files.HoldsReleased); files.AssertClean(publisher);
    }

    [Fact]
    public async Task RepeatedCancellationAndCleanupFailuresDoNotAccumulatePublisherResources()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var failCleanup = true; CancellationTokenSource? caller = null;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk) caller!.Cancel();
            return step == LocalDiskOutputStep.BeforeCleanup && failCleanup ? ValueTask.FromException(new DiskOutputFilesystemException(DiskOutputIssue.AccessDenied)) : ValueTask.CompletedTask;
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        try
        {
            for (var iteration = 0; iteration < 10; iteration++)
            {
                using var current = new CancellationTokenSource(); caller = current; failCleanup = true;
                var result = await owner.ExecuteAsync(files.Request(registration.Destination, item), current.Token);
                Assert.Equal(DiskOutputStatus.Cancelled, result.Items[0].Publication.Status); Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State);
                Assert.Equal(1, publisher.Counters.ActiveLeases); Assert.Equal(4096, publisher.Counters.ReservedStagingBytes); Assert.Equal(1, publisher.Counters.StagingFiles);
                Assert.Equal(DiskOutputIssue.CleanupRequired, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue);
                failCleanup = false; await owner.RecoverCleanupAsync(); files.AssertClean(publisher); Assert.Equal(1, publisher.Counters.Registrations);
            }
            Assert.Equal(10, files.HoldsReleased);
        }
        finally { failCleanup = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task PublisherDisposeRefusesUnresolvedLeasesAndRemainsAvailableForTheirCleanup()
    {
        await using var files = new FilesystemFixture(); await using var publisher = new LocalDiskOutputPublisher();
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        var request = files.Request(registration.Destination, OutputFixtures.Local());
        var prepared = await publisher.PrepareAsync(new(request, request.Plan.Items[0]), CancellationToken.None);
        try
        {
            Assert.Equal(DiskOutputIssue.CleanupRequired, (await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.DisposeAsync().AsTask())).Issue);
            Assert.Equal(1, publisher.Counters.ActiveLeases);
        }
        finally { await prepared.Lease!.ReleaseAsync(CancellationToken.None); }
        await publisher.DisposeAsync(); Assert.Equal(0, publisher.Counters.ActiveLeases);
    }

    [Fact]
    public async Task MetadataAndPublicationNeverRunOnTheSubmittingSynchronizationContext()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var observed = 0; await using var publisher = new LocalDiskOutputPublisher(faultHook: (_, _, _) =>
        { Assert.Null(SynchronizationContext.Current); Interlocked.Increment(ref observed); return ValueTask.CompletedTask; });
        var previous = SynchronizationContext.Current; Task<LocalDiskOutputRegistration> registrationTask;
        try { SynchronizationContext.SetSynchronizationContext(new ForbiddenContext()); registrationTask = publisher.RegisterDestinationAsync(files.Target, true); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        await using var registration = await registrationTask; await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        Task<DiskOutputBatchResult> batch;
        try { SynchronizationContext.SetSynchronizationContext(new ForbiddenContext()); batch = owner.ExecuteAsync(files.Request(registration.Destination, item)); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Assert.Single((await batch).PublishedFiles); Assert.True(observed >= 5); files.AssertClean(publisher);
    }

    private sealed class ForbiddenContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("Unexpected caller-context dispatch.");
        public override void Send(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("Unexpected caller-context dispatch.");
    }

    [Fact]
    public async Task TwoOwnedPumpsAndEightAdmittedJobsRejectAnUnboundedMetadataQueue()
    {
        await using var files = new FilesystemFixture(); var items = new[] { OutputFixtures.Local(), OutputFixtures.Local() };
        foreach (var item in items) await files.AddAsync(item);
        var entered = OutputFixtures.Signal(); var proceed = OutputFixtures.Signal(); var arrived = 0;
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
        { if (step == LocalDiskOutputStep.BeforeCommit && context.Probe == 0) { if (Interlocked.Increment(ref arrived) == 2) entered.TrySetResult(); await proceed.Task.WaitAsync(token); } });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        var owners = new[] { new DiskOutputWorkflow(files, publisher, new FakeFacts()), new DiskOutputWorkflow(files, publisher, new FakeFacts()) };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var batches = owners.Select((owner, index) => owner.ExecuteAsync(files.Request(registration.Destination, items[index]), deadline.Token)).ToArray();
        Task<LocalDiskOutputRegistration>[] pending = [];
        try
        {
            await entered.Task.WaitAsync(deadline.Token);
            pending = Enumerable.Range(0, 6).Select(_ => publisher.RegisterDestinationAsync(files.Target, true, deadline.Token)).ToArray();
            Assert.Equal(8, publisher.Counters.AdmittedJobs);
            Assert.Equal(DiskOutputIssue.CapacityExceeded, (await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.RegisterDestinationAsync(files.Target, true, deadline.Token))).Issue);
            Assert.Equal(8, publisher.Counters.AdmittedJobs); proceed.TrySetResult();
            await Task.WhenAll(batches); await Task.WhenAll(pending); files.AssertClean(publisher);
        }
        finally
        {
            proceed.TrySetResult(); deadline.Cancel(); await Task.WhenAll(batches);
            try { await Task.WhenAll(pending); } catch (OperationCanceledException) { }
            foreach (var task in pending) if (task.IsCompletedSuccessfully) await (await task).DisposeAsync();
            foreach (var owner in owners) await owner.DisposeAsync();
        }
    }
}
