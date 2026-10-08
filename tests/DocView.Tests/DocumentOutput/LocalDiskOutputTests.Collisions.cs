using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DocView.Tests.DocumentOutput;

public sealed partial class LocalDiskOutputTests
{
    [Theory]
    [InlineData(DiskOutputCollisionIntent.CopyName)]
    [InlineData(DiskOutputCollisionIntent.Replace)]
    [InlineData(DiskOutputCollisionIntent.Skip)]
    [InlineData(DiskOutputCollisionIntent.Cancel)]
    public async Task ExplicitCollisionPolicyPreservesOriginalsAndReportsEachItem(DiskOutputCollisionIntent policy)
    {
        await using var files = new FilesystemFixture();
        var first = OutputFixtures.Local(); var second = OutputFixtures.Local("later");
        await files.AddAsync(first); await files.AddAsync(second);
        var originalHash = await FilesystemFixture.HashAsync(files.Sources[first.CapturedFacts.ItemId].Path);
        string target = Path.Combine(files.Target, "sample.bin");
        await File.WriteAllTextAsync(target, "existing destination");
        await using var publisher = new LocalDiskOutputPublisher();
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var workflow = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var baseline = files.Request(registration.Destination, first, second);
        var result = await workflow.ExecuteAsync(new(baseline.OperationId, baseline.Plan, baseline.Destination, policy));
        Assert.Equal(2, result.Items.Length);
        if (policy == DiskOutputCollisionIntent.Replace)
        {
            Assert.Equal(DiskOutputStatus.Published, result.Items[0].Publication.Status);
            Assert.Equal(originalHash, await FilesystemFixture.HashAsync(target));
        }
        else
        {
            Assert.Equal("existing destination", await File.ReadAllTextAsync(target));
            Assert.Equal(policy == DiskOutputCollisionIntent.CopyName ? DiskOutputStatus.Published :
                policy == DiskOutputCollisionIntent.Skip ? DiskOutputStatus.Skipped : DiskOutputStatus.Cancelled, result.Items[0].Publication.Status);
        }
        Assert.Equal(policy == DiskOutputCollisionIntent.Cancel ? DiskOutputStatus.Skipped : DiskOutputStatus.Published, result.Items[1].Publication.Status);
        Assert.Equal(originalHash, await FilesystemFixture.HashAsync(files.Sources[first.CapturedFacts.ItemId].Path));
        files.AssertClean(publisher);
    }

    [Fact]
    public async Task LockedReplacementKeepsOldTargetAndReleasesPreparedOutput()
    {
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(logs.Path);
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        byte[] sourceHash = await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path);
        string target = Path.Combine(files.Target, "sample.bin"); await File.WriteAllTextAsync(target, "existing destination");
        await using var publisher = new LocalDiskOutputPublisher(logger: logging.CreateLogger<LocalDiskOutputPublisher>());
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var workflow = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var baseline = files.Request(registration.Destination, item);
        using (var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = await workflow.ExecuteAsync(new(baseline.OperationId, baseline.Plan, baseline.Destination, DiskOutputCollisionIntent.Replace));
            Assert.Empty(result.PublishedFiles);
            Assert.Contains(result.Items[0].Publication.Issue, new[] { DiskOutputIssue.Locked, DiskOutputIssue.AccessDenied });
        }
        Assert.Equal("existing destination", await File.ReadAllTextAsync(target)); files.AssertClean(publisher);
        Assert.Equal(sourceHash, await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path));
        // Explicit new local-only publication after releasing the blocker; this never repeats an archive audit/save/send.
        var retry = await workflow.ExecuteAsync(new(Guid.NewGuid(), baseline.Plan, baseline.Destination, DiskOutputCollisionIntent.Replace));
        Assert.Single(retry.PublishedFiles); Assert.Equal(sourceHash, await FilesystemFixture.HashAsync(target)); files.AssertClean(publisher);
        await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("DiskPublicationFileFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(baseline.OperationId, fields.GetProperty("OperationId").GetGuid());
        Assert.Equal("PublishTarget", fields.GetProperty("Step").GetString());
        Assert.Contains(fields.GetProperty("WindowsErrorCode").GetInt32(), new[] { 5, 32, 33 });
        Assert.DoesNotContain(target, line, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacementCancellationPreservesConfirmedCommitAndOriginalSource(bool afterCommit)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var sourceHash = await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path);
        string target = Path.Combine(files.Target, "sample.bin"); await File.WriteAllTextAsync(target, "existing destination");
        using var caller = new CancellationTokenSource();
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) =>
        {
            if (step == (afterCommit ? LocalDiskOutputStep.Committed : LocalDiskOutputStep.BeforeCommit)) caller.Cancel();
            return ValueTask.CompletedTask;
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var workflow = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var baseline = files.Request(registration.Destination, item);
        var result = await workflow.ExecuteAsync(new(baseline.OperationId, baseline.Plan, baseline.Destination,
            DiskOutputCollisionIntent.Replace), caller.Token).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(afterCommit ? DiskOutputStatus.Published : DiskOutputStatus.Cancelled, result.Items[0].Publication.Status);
        if (afterCommit) Assert.Equal(sourceHash, await FilesystemFixture.HashAsync(target));
        else Assert.Equal("existing destination", await File.ReadAllTextAsync(target));
        Assert.Equal(sourceHash, await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path));
        files.AssertClean(publisher);
    }
}
