using DocView.Application;
using DocView.Domain;

namespace DocView.Tests.DocumentOutput;

public sealed class DiskOutputWorkflowTests
{
    [Fact]
    public async Task KnownPartialFailurePreservesOrderAndConfirmedReceipts()
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher(); var facts = new FakeFacts();
        var prepared = 0;
        publisher.Configure = lease => { if (++prepared == 2) lease.Publish = (_, _, _) => ValueTask.FromResult(OutputFixtures.Failed(DiskOutputIssue.DiskFull)); };
        await using var owner = new DiskOutputWorkflow(source, publisher, facts);
        var request = OutputFixtures.Request(3); var result = await owner.ExecuteAsync(request);
        Assert.Equal(new[] { DiskOutputStatus.Published, DiskOutputStatus.Failed, DiskOutputStatus.Published }, result.Items.Select(item => item.Publication.Status));
        Assert.Equal(request.Plan.Items.Select(item => item.ReviewedFacts.ItemId), result.Items.Select(item => item.ItemId));
        Assert.Equal(2, result.PublishedFiles.Count()); Assert.All(source.Leases, lease => Assert.Equal(1, lease.Releases));
        Assert.All(publisher.Leases, lease => Assert.Equal(1, lease.Releases));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task R1UnresolvedCleanupStopsBatchAndSubmissionsUntilExplicitRecovery(bool artifactFails, bool timeout)
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher(); var fault = true;
        async ValueTask Release(CancellationToken token)
        { if (!fault) return; if (timeout) await Task.Delay(Timeout.Infinite, token); else throw new IOException("synthetic"); }
        source.Acquire = (prep, _) =>
        {
            var lease = new FakeArtifact(prep) { Release = artifactFails ? Release : null }; source.Leases.Add(lease);
            return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
        };
        publisher.Configure = lease => lease.Release = artifactFails ? null : Release;
        var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts(), cleanupTimeout: TimeSpan.FromMilliseconds(100));
        try
        {
            var result = await owner.ExecuteAsync(OutputFixtures.Request(2)).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(DiskOutputStatus.Published, result.Items[0].Publication.Status);
            Assert.Equal(timeout ? DiskOutputCleanupStatus.TimedOut : DiskOutputCleanupStatus.Failed, result.Items[0].Cleanup);
            Assert.Equal(DiskOutputIssue.NotAttempted, result.Items[1].Publication.Issue);
            Assert.Equal(1, source.Calls); Assert.Equal(1, source.Leases[0].Releases); Assert.Equal(1, publisher.Leases[0].Releases);
            Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State);
            var blocked = await owner.ExecuteAsync(OutputFixtures.Request());
            Assert.Equal(DiskOutputIssue.CleanupRequired, blocked.Items[0].Publication.Issue); Assert.Equal(1, source.Calls);
            Assert.Equal(DiskOutputIssue.CleanupRequired, (await owner.RecoverCleanupAsync()).Issue);
            fault = false;
            Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State);
            Assert.Equal(DiskOutputStatus.Published, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Publication.Status);
            Assert.Single(result.PublishedFiles); // Recovery did not replay or replace the earlier receipt.
        }
        finally { fault = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task R1BothFailedReleasesAreRetainedAndIndependentlyRetried()
    {
        var fault = true; var source = new FakeArtifacts(); var publisher = new FakePublisher();
        ValueTask Release(CancellationToken _) => fault ? ValueTask.FromException(new IOException("synthetic")) : ValueTask.CompletedTask;
        source.Acquire = (prep, _) => { var lease = new FakeArtifact(prep) { Release = Release }; source.Leases.Add(lease); return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease)); };
        publisher.Configure = lease => lease.Release = Release;
        var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        try
        {
            await owner.ExecuteAsync(OutputFixtures.Request(3));
            Assert.Equal(1, source.Leases[0].Releases); Assert.Equal(1, publisher.Leases[0].Releases);
            await owner.RecoverCleanupAsync(); Assert.Equal(2, source.Leases[0].Releases); Assert.Equal(2, publisher.Leases[0].Releases);
            fault = false; Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State);
            await owner.RecoverCleanupAsync(); Assert.Equal(3, source.Leases[0].Releases); Assert.Equal(3, publisher.Leases[0].Releases);
        }
        finally { fault = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Theory]
    [InlineData("null-artifact")]
    [InlineData("null-destination")]
    [InlineData("wrong-artifact")]
    [InlineData("wrong-destination")]
    [InlineData("artifact-refusal")]
    [InlineData("publisher-refusal")]
    public async Task R2EveryPrepublicationProtocolViolationFailsStopsAndCleansTransferredLeases(string fault)
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher();
        if (fault is "null-artifact" or "wrong-artifact" or "artifact-refusal")
            source.Acquire = (prep, _) =>
            {
                if (fault == "null-artifact") return ValueTask.FromResult<DiskOutputPreparation<IDiskOutputArtifactLease>>(null!);
                if (fault == "artifact-refusal") return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(DiskOutputIssue.ProtocolViolation));
                var lease = new FakeArtifact(prep with { Request = OutputFixtures.Request() }); source.Leases.Add(lease);
                return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
            };
        if (fault is "null-destination" or "publisher-refusal") publisher.Prepare = (_, _) =>
            ValueTask.FromResult(fault == "null-destination" ? null! : DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.ProtocolViolation));
        if (fault == "wrong-destination") publisher.Configure = lease => lease.Preparation = lease.Preparation with { Request = OutputFixtures.Request() };
        await using var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(OutputFixtures.Request(2));
        Assert.Equal(DiskOutputStatus.Failed, result.Items[0].Publication.Status);
        Assert.Equal(DiskOutputIssue.ProtocolViolation, result.Items[0].Publication.Issue);
        Assert.Equal(DiskOutputIssue.NotAttempted, result.Items[1].Publication.Issue); Assert.Equal(1, source.Calls);
        Assert.All(source.Leases, lease => Assert.Equal(1, lease.Releases)); Assert.All(publisher.Leases, lease => Assert.Equal(1, lease.Releases));
    }

    [Theory]
    [InlineData("missing", DiskOutputIssue.AuditAdmissionMissing)]
    [InlineData("mismatched", DiskOutputIssue.AuditAdmissionMissing)]
    [InlineData("zero", DiskOutputIssue.AuditAdmissionMissing)]
    [InlineData("local-synthetic", DiskOutputIssue.InvalidPreparation)]
    public async Task ArchiveAdmissionCannotBeInventedOrBorrowedByLocalOutput(string fault, DiskOutputIssue expected)
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher();
        source.Acquire = (prep, _) =>
        {
            var lease = new FakeArtifact(prep)
            {
                ArchivePreparation = fault switch
                {
                    "missing" => null,
                    "mismatched" => new(123, 999, 99),
                    "zero" => new(123, 456, 0),
                    _ => new(123, 456, 99)
                }
            };
            source.Leases.Add(lease); return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
        };
        var plan = OutputFixtures.Plan(fault == "local-synthetic" ? OutputFixtures.Local() : OutputFixtures.Paged(true));
        await using var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(new(Guid.NewGuid(), plan, new(Guid.NewGuid())));
        Assert.Equal(expected, result.Items[0].Publication.Issue); Assert.Equal(0, publisher.Calls); Assert.Equal(1, source.Leases[0].Releases);
    }

    [Theory]
    [InlineData("source", DiskOutputIssue.SourceChanged)]
    [InlineData("version", DiskOutputIssue.SourceChanged)]
    [InlineData("revision", DiskOutputIssue.SourceChanged)]
    [InlineData("available", DiskOutputIssue.SourceChanged)]
    [InlineData("rights", DiskOutputIssue.RightsDenied)]
    [InlineData("support", DiskOutputIssue.UnsupportedCapability)]
    [InlineData("unavailable", DiskOutputIssue.FactsUnavailable)]
    [InlineData("extra", DiskOutputIssue.FactsUnavailable)]
    [InlineData("timedout", DiskOutputIssue.TimedOut)]
    public async Task LastGuardUsesExactCurrentSourceAndRightsAndPreservesRefusal(string change, DiskOutputIssue expected)
    {
        var facts = new FakeFacts
        {
            Read = (item, _) =>
        {
            var current = item.ReviewedFacts;
            current = change switch
            {
                "source" => current with { Source = new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.ScanFolder) },
                "version" => current with { ContentVersion = Guid.NewGuid() },
                "revision" => current with { EditingRevision = 2 },
                "available" => current with { Available = false },
                "rights" => current with { Rights = default },
                "support" => current with { SupportedTransports = default },
                _ => current
            };
            return ValueTask.FromResult(change switch
            {
                "unavailable" => OutputFactsReadResult.Unavailable(),
                "timedout" => OutputFactsReadResult.TimedOut(),
                "extra" => OutputFactsReadResult.Completed([current, current]),
                _ => OutputFactsReadResult.Completed([current])
            });
        }
        };
        await using var owner = new DiskOutputWorkflow(new FakeArtifacts(), new FakePublisher(), facts);
        var result = await owner.ExecuteAsync(OutputFixtures.Request());
        Assert.Empty(result.PublishedFiles); Assert.Equal(expected, result.Items[0].Publication.Issue);
    }

    [Theory]
    [InlineData("before")]
    [InlineData("acquire")]
    [InlineData("prepare")]
    [InlineData("late")]
    public async Task CancellationRespectsTransfersAndConfirmedPublication(string point)
    {
        using var caller = new CancellationTokenSource(); var source = new FakeArtifacts(); var publisher = new FakePublisher();
        if (point == "before") caller.Cancel();
        if (point == "acquire") source.Acquire = (prep, _) =>
        { var lease = new FakeArtifact(prep); source.Leases.Add(lease); caller.Cancel(); return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease)); };
        if (point == "prepare") publisher.Configure = _ => caller.Cancel();
        if (point == "late") publisher.Configure = lease => lease.Publish = async (artifact, guard, token) =>
        { Assert.Equal(DiskOutputIssue.None, await guard.ReviewAsync(token)); caller.Cancel(); return DiskPublicationOutcome.Published(OutputFixtures.File(lease.Preparation, artifact.Length)); };
        await using var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(OutputFixtures.Request(2), caller.Token);
        Assert.Equal(point == "late" ? DiskOutputStatus.Published : DiskOutputStatus.Cancelled, result.Items[0].Publication.Status);
        Assert.Equal(DiskOutputStatus.Cancelled, result.Items[1].Publication.Status);
        Assert.All(source.Leases, lease => { Assert.Equal(1, lease.Releases); Assert.False(lease.CleanupTokenCancelled); });
        Assert.Equal(point == "before" ? 0 : 1, source.Calls);
    }

    [Fact]
    public async Task TimeoutBeforePublicationDiffersFromCallerCancelAndOwnerCanClose()
    {
        var source = new FakeArtifacts { Acquire = async (_, token) => { await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException(); } };
        await using var owner = new DiskOutputWorkflow(source, new FakePublisher(), new FakeFacts(), TimeSpan.FromMilliseconds(100));
        var result = await owner.ExecuteAsync(OutputFixtures.Request(2)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.All(result.Items, item => { Assert.Equal(DiskOutputStatus.Failed, item.Publication.Status); Assert.Equal(DiskOutputIssue.TimedOut, item.Publication.Issue); });
    }

    [Fact]
    public async Task ConcurrentBatchIsBusyAndCloseCancelsDrainsItsActualOwnedJob()
    {
        var entered = OutputFixtures.Signal(); var source = new FakeArtifacts
        {
            Acquire = async (_, token) =>
        { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException(); }
        };
        var owner = new DiskOutputWorkflow(source, new FakePublisher(), new FakeFacts());
        var batch = owner.ExecuteAsync(OutputFixtures.Request());
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(DiskOutputIssue.Busy, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Publication.Issue);
            Assert.Equal(DiskOutputIssue.Busy, (await owner.RecoverCleanupAsync()).Issue);
            Assert.Equal(DiskOutputOwnerState.Closed, (await owner.CloseAsync().WaitAsync(TimeSpan.FromSeconds(10))).State);
            Assert.Equal(DiskOutputStatus.Cancelled, (await batch).Items[0].Publication.Status);
            Assert.Equal(DiskOutputIssue.OwnerClosed, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Publication.Issue);
        }
        finally { await owner.CloseAsync(); await batch; await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task RecoverExecuteAndCloseCannotOverlapReleaseOrStartANewPublication()
    {
        var entered = OutputFixtures.Signal(); var proceed = OutputFixtures.Signal(); var recover = false; var source = new FakeArtifacts();
        source.Acquire = (prep, _) =>
        {
            var lease = new FakeArtifact(prep)
            {
                Release = async token =>
            { if (!recover) throw new IOException("synthetic"); entered.TrySetResult(); await proceed.Task.WaitAsync(token); }
            }; source.Leases.Add(lease);
            return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
        };
        var owner = new DiskOutputWorkflow(source, new FakePublisher(), new FakeFacts()); await owner.ExecuteAsync(OutputFixtures.Request());
        recover = true; var recovery = owner.RecoverCleanupAsync(); Task<DiskOutputRecoveryResult>? close = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(DiskOutputIssue.Busy, (await owner.RecoverCleanupAsync()).Issue);
            Assert.Equal(DiskOutputIssue.Busy, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Publication.Issue);
            close = owner.CloseAsync(); Assert.False(close.IsCompleted);
            proceed.TrySetResult(); await recovery; Assert.Equal(DiskOutputOwnerState.Closed, (await close).State);
            Assert.Equal(1, source.Calls); Assert.Equal(2, source.Leases[0].Releases);
        }
        finally { proceed.TrySetResult(); await recovery; if (close is not null) await close; await owner.DisposeAsync(); }
    }

    [Fact]
    public async Task FailedDisposeKeepsClosedQuarantineRecoverableWithoutReplayingPublish()
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher(); var fault = true;
        publisher.Configure = lease => lease.Release = _ => fault ? ValueTask.FromException(new IOException("synthetic")) : ValueTask.CompletedTask;
        var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        try
        {
            var first = await owner.ExecuteAsync(OutputFixtures.Request());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
            Assert.Equal(DiskOutputOwnerState.ClosedQuarantined, owner.State);
            Assert.Equal(DiskOutputIssue.OwnerClosed, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Publication.Issue);
            fault = false; Assert.Equal(DiskOutputOwnerState.Closed, (await owner.RecoverCleanupAsync()).State);
            Assert.Single(first.PublishedFiles); Assert.Equal(1, source.Calls); Assert.Equal(1, publisher.Leases[0].Publishes);
        }
        finally { fault = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("missing-guard")]
    [InlineData("duplicate")]
    [InlineData("wrong-id")]
    [InlineData("wrong-length")]
    [InlineData("foreign.bin")]
    [InlineData("sample_copy_0.bin")]
    [InlineData("sample_copy_01.bin")]
    [InlineData("sample_copy_-1.bin")]
    [InlineData("sample_copy_2147483648.bin")]
    [InlineData("sample_copy_.bin")]
    public async Task UnknownAndAllReceiptViolationsStopWithoutLosingConfirmedFiles(string fault)
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher(); var publication = Guid.NewGuid();
        publisher.Configure = lease => lease.Publish = async (artifact, guard, token) =>
        {
            if (fault == "unknown") return DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, DiskOutputIssue.PublicationUnconfirmed);
            if (fault != "missing-guard") Assert.Equal(DiskOutputIssue.None, await guard.ReviewAsync(token));
            var receipt = OutputFixtures.File(lease.Preparation, artifact.Length, fault == "duplicate" ? publication : null);
            receipt = fault switch
            {
                "wrong-id" => receipt with { ItemId = Guid.NewGuid() },
                "wrong-length" => receipt with { Length = 900 },
                "missing-guard" or "duplicate" => receipt,
                _ => receipt with { LogicalFileName = fault }
            };
            return DiskPublicationOutcome.Published(receipt);
        };
        await using var owner = new DiskOutputWorkflow(source, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(OutputFixtures.Request(3));
        var attempted = fault == "duplicate" ? 2 : 1;
        Assert.Equal(attempted, source.Calls); Assert.Equal(DiskOutputIssue.NotAttempted, result.Items[attempted].Publication.Issue);
        if (fault is "missing-guard" or "duplicate") { Assert.Equal(attempted, result.PublishedFiles.Count()); Assert.Equal(DiskOutputIssue.ProtocolViolation, result.Items[attempted - 1].WorkflowIssue); }
        else { Assert.Empty(result.PublishedFiles); Assert.Equal(DiskOutputStatus.Unknown, result.Items[0].Publication.Status); }
    }

    [Fact]
    public async Task CleanupDeadlineRemainsTimedOutWhenAPortWrapsItsCancellationInAnotherException()
    {
        var fault = true; var publisher = new FakePublisher
        {
            Configure = lease => lease.Release = async token =>
        { if (!fault) return; try { await Task.Delay(Timeout.Infinite, token); } catch (OperationCanceledException) { throw new IOException("synthetic wrapper"); } }
        };
        var owner = new DiskOutputWorkflow(new FakeArtifacts(), publisher, new FakeFacts(), cleanupTimeout: TimeSpan.FromMilliseconds(100));
        try
        {
            Assert.Equal(DiskOutputCleanupStatus.TimedOut, (await owner.ExecuteAsync(OutputFixtures.Request())).Items[0].Cleanup);
            Assert.Equal(DiskOutputOwnerState.Quarantined, owner.State); fault = false; Assert.Equal(DiskOutputOwnerState.Ready, (await owner.RecoverCleanupAsync()).State);
        }
        finally { fault = false; await owner.RecoverCleanupAsync(); await owner.DisposeAsync(); }
    }
}
