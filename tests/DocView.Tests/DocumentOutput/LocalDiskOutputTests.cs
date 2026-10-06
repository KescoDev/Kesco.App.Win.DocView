using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.DocumentOutput;

public sealed partial class LocalDiskOutputTests
{
    [Fact]
    public async Task RealSelectionPublishesReopensExactBytesAndNeverChangesSource()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local("счёт.pdf"); await files.AddAsync(item, 130001);
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        var facts = new FakeFacts(); await using var owner = new DiskOutputWorkflow(files, publisher, facts);
        var request = files.Request(registration.Destination, item); var result = await owner.ExecuteAsync(request);
        var file = Assert.Single(result.PublishedFiles); Assert.Equal("счёт.pdf.bin", file.LogicalFileName);
        Assert.Equal(request.OperationId, file.OperationId); Assert.Equal(item.CapturedFacts.ItemId, file.ItemId); Assert.Equal(130001, file.Length);
        Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path), await FilesystemFixture.HashAsync(files.PublishedPath(file)));
        Assert.Equal(1, facts.Calls); Assert.Equal(1, files.HoldsReleased); files.AssertClean(publisher);
        await files.Acquired[0].ReleaseAsync(CancellationToken.None); Assert.Equal(1, files.HoldsReleased);
    }

    [Theory]
    [InlineData("none", "sample.bin")]
    [InlineData("file", "sample_copy_2.bin")]
    [InlineData("case", "sample_copy_1.bin")]
    [InlineData("directory", "sample_copy_1.bin")]
    [InlineData("locked", "sample_copy_1.bin")]
    public async Task ExistingNamesAreOccupiedAndNeverOverwritten(string collision, string expected)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var basePath = Path.Combine(files.Target, collision == "case" ? "SAMPLE.BIN" : "sample.bin"); FileStream? locked = null;
        if (collision is "file" or "case" or "locked") await File.WriteAllTextAsync(basePath, "foreign fixture bytes");
        if (collision == "file") await File.WriteAllTextAsync(Path.Combine(files.Target, "sample_copy_1.bin"), "also foreign");
        if (collision == "directory") Directory.CreateDirectory(basePath);
        if (collision == "locked") locked = new(basePath, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
            await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
            var file = Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, item))).PublishedFiles);
            Assert.Equal(expected, file.LogicalFileName); files.AssertClean(publisher);
        }
        finally { locked?.Dispose(); }
        if (collision is "file" or "case" or "locked") Assert.Equal("foreign fixture bytes", await File.ReadAllTextAsync(basePath));
    }

    [Fact]
    public async Task BatchSameNamesProduceDistinctFinishedFilesInOrder()
    {
        await using var files = new FilesystemFixture(); var items = Enumerable.Range(0, 3).Select(_ => OutputFixtures.Local()).ToArray();
        for (var index = 0; index < items.Length; index++) await files.AddAsync(items[index], 17000, (byte)(30 + index));
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, items));
        Assert.Equal(new[] { "sample.bin", "sample_copy_1.bin", "sample_copy_2.bin" }, result.PublishedFiles.Select(file => file.LogicalFileName));
        foreach (var file in result.PublishedFiles) Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[file.ItemId].Path), await FilesystemFixture.HashAsync(files.PublishedPath(file)));
        files.AssertClean(publisher);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CollisionBetweenGuardAndCommitRetriesWithANewGuardOrHonoursRevocation(bool revoke)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var changed = false; var facts = new FakeFacts
        {
            Read = (plan, _) => ValueTask.FromResult(OutputFactsReadResult.Completed(
            [changed && revoke ? plan.ReviewedFacts with { Rights = default } : plan.ReviewedFacts]))
        };
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
        { if (step == LocalDiskOutputStep.BeforeCommit && context.Probe == 0) { await File.WriteAllTextAsync(context.CandidatePath!, "racing foreign", token); changed = true; } });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); await using var owner = new DiskOutputWorkflow(files, publisher, facts);
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(2, facts.Calls); Assert.Equal("racing foreign", await File.ReadAllTextAsync(Path.Combine(files.Target, "sample.bin")));
        if (revoke) { Assert.Empty(result.PublishedFiles); Assert.Equal(DiskOutputIssue.RightsDenied, result.Items[0].Publication.Issue); }
        else Assert.Equal("sample_copy_1.bin", Assert.Single(result.PublishedFiles).LogicalFileName);
        files.AssertClean(publisher);
    }

    [Fact]
    public async Task RevocationAfterStagingCannotPublishAnyFile()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        var revoked = false; var facts = new FakeFacts
        {
            Read = (plan, _) => ValueTask.FromResult(OutputFactsReadResult.Completed(
            [plan.ReviewedFacts with { Rights = revoked ? default : OutputFixtures.All }]))
        };
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) => { if (step == LocalDiskOutputStep.CopyChunk) revoked = true; return ValueTask.CompletedTask; });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); await using var owner = new DiskOutputWorkflow(files, publisher, facts);
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(DiskOutputIssue.RightsDenied, result.Items[0].Publication.Issue); Assert.Empty(Directory.EnumerateFiles(files.Target)); files.AssertClean(publisher);
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("commit")]
    [InlineData("late")]
    [InlineData("timeout")]
    public async Task CopyAndCommitCancellationHaveKnownEffectsAndIndependentCleanup(string point)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item, 200000);
        using var caller = new CancellationTokenSource();
        await using var publisher = new LocalDiskOutputPublisher(faultHook: async (step, _, token) =>
        {
            if (point == "copy" && step == LocalDiskOutputStep.CopyChunk || point == "commit" && step == LocalDiskOutputStep.BeforeCommit ||
                point == "late" && step == LocalDiskOutputStep.Committed) caller.Cancel();
            if (point == "timeout" && step == LocalDiskOutputStep.CopyChunk) await Task.Delay(Timeout.Infinite, token);
        });
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts(), point == "timeout" ? TimeSpan.FromMilliseconds(150) : null);
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item), caller.Token).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(point == "late" ? DiskOutputStatus.Published : point == "timeout" ? DiskOutputStatus.Failed : DiskOutputStatus.Cancelled, result.Items[0].Publication.Status);
        if (point == "timeout") Assert.Equal(DiskOutputIssue.TimedOut, result.Items[0].Publication.Issue);
        Assert.Equal(1, files.HoldsReleased); files.AssertClean(publisher);
    }

    [Theory]
    [InlineData(DiskOutputIssue.DiskFull)]
    [InlineData(DiskOutputIssue.AccessDenied)]
    [InlineData(DiskOutputIssue.Locked)]
    [InlineData(DiskOutputIssue.DependencyFailure)]
    public async Task InjectedMidCopyFaultsAreTypedAndLeaveNoCompletedOrForeignFile(DiskOutputIssue issue)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item, 200000);
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) => step == LocalDiskOutputStep.CopyChunk ?
            ValueTask.FromException(new DiskOutputFilesystemException(issue)) : ValueTask.CompletedTask);
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(issue, result.Items[0].Publication.Issue); Assert.Empty(result.PublishedFiles); files.AssertClean(publisher);
        Assert.Equal(200000, new FileInfo(files.Sources[item.CapturedFacts.ItemId].Path).Length);
    }

    [Theory]
    [InlineData(4000)]
    [InlineData(4200)]
    public async Task ShortOrExtraFinishedBytesAreProtocolFailuresAndNotPublished(long declared)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item, 4096, declaredLength: declared);
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(DiskOutputIssue.ProtocolViolation, result.Items[0].Publication.Issue); Assert.Empty(result.PublishedFiles); files.AssertClean(publisher);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("NUL.txt")]
    [InlineData("com1")]
    [InlineData("LPT²")]
    [InlineData("has?invalid")]
    [InlineData("raw\u0001control")]
    [InlineData("trailing", "")]
    public async Task InvalidWindowsNamesAreExplicitRefusalsWithoutSilentRepair(string name, string extension = "bin")
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(name, extension); await files.AddAsync(item);
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        var result = await owner.ExecuteAsync(files.Request(registration.Destination, item));
        Assert.Equal(DiskOutputIssue.UnsupportedName, result.Items[0].Publication.Issue); Assert.Empty(result.PublishedFiles); files.AssertClean(publisher);
    }

    [Fact]
    public async Task LongCustomNameIsGatedAndAutomaticAndCustomNamesStayDistinct()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(new string('x', 256)); await files.AddAsync(item);
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        Assert.Equal(DiskOutputIssue.UnsupportedName, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue);
        var custom = OutputFixtures.Local("automatic"); custom = custom with { Name = custom.Name with { UseAutomaticName = false, RawRequestedName = "мой файл.pdf", IsMainImage = false, ImageIndex = 2 } };
        await files.AddAsync(custom); Assert.Equal("мой файл.pdf.bin", Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, custom))).PublishedFiles).LogicalFileName);
        var automatic = OutputFixtures.Local("авто"); automatic = automatic with { Name = automatic.Name with { IsMainImage = false, ImageIndex = 2 } }; await files.AddAsync(automatic);
        Assert.Equal("авто_2.bin", Assert.Single((await owner.ExecuteAsync(files.Request(registration.Destination, automatic))).PublishedFiles).LogicalFileName); files.AssertClean(publisher);
    }

    [Fact]
    public async Task MissingDisposedLostOrUntrustedDestinationIsRefused()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        await using var publisher = new LocalDiskOutputPublisher(); await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        Assert.Equal(DiskOutputIssue.DestinationUnavailable, (await owner.ExecuteAsync(files.Request(new(Guid.NewGuid()), item))).Items[0].Publication.Issue);
        var registration = await publisher.RegisterDestinationAsync(files.Target, true); await registration.DisposeAsync();
        Assert.Equal(DiskOutputIssue.DestinationUnavailable, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue);
        await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.RegisterDestinationAsync(files.Target, false));
        await Assert.ThrowsAsync<DiskOutputFilesystemException>(() => publisher.RegisterDestinationAsync(@"\\fixture.invalid\share", true));
        await using var lost = await publisher.RegisterDestinationAsync(files.Target, true); Directory.Delete(files.Target);
        Assert.Equal(DiskOutputIssue.DestinationUnavailable, (await owner.ExecuteAsync(files.Request(lost.Destination, item))).Items[0].Publication.Issue);
        Directory.CreateDirectory(files.Target); files.AssertClean(publisher);
    }

    [Fact]
    public async Task UnsupportedForeignArtifactIsRefusedRatherThanCastOrReopened()
    {
        await using var files = new FilesystemFixture(); await using var publisher = new LocalDiskOutputPublisher();
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(new FakeArtifacts(), publisher, new FakeFacts());
        Assert.Equal(DiskOutputIssue.UnsupportedCapability, (await owner.ExecuteAsync(files.Request(registration.Destination, OutputFixtures.Local()))).Items[0].Publication.Issue);
        files.AssertClean(publisher);
    }

    [Theory]
    [InlineData(DiskOutputIssue.Locked)]
    [InlineData(DiskOutputIssue.DiskFull)]
    [InlineData(DiskOutputIssue.AccessDenied)]
    public async Task NativeFaultClassificationUsesTypeAndHResultRatherThanMisleadingExceptionMessage(DiskOutputIssue expected)
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item);
        Exception error = expected switch
        {
            DiskOutputIssue.Locked => new IOException("disk full fixture message", unchecked((int)0x80070020)),
            DiskOutputIssue.DiskFull => new IOException("access denied fixture message", unchecked((int)0x80070070)),
            _ => new UnauthorizedAccessException("locked fixture message")
        };
        await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) => step == LocalDiskOutputStep.CopyChunk ? ValueTask.FromException(error) : ValueTask.CompletedTask);
        await using var registration = await publisher.RegisterDestinationAsync(files.Target, true); await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        Assert.Equal(expected, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue); files.AssertClean(publisher);
    }

    [Fact]
    public async Task FullTargetPathLimitIsAnExplicitGateEvenWhenTheComponentFitsWindows()
    {
        await using var files = new FilesystemFixture();
        var item = OutputFixtures.Local(new string('x', 241 - files.Target.Length - 1 - ".bin".Length)); await files.AddAsync(item);
        Assert.True(item.Name.AutomaticBaseName.Length <= 255);
        await using var publisher = new LocalDiskOutputPublisher(); await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
        await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
        Assert.Equal(DiskOutputIssue.UnsupportedName, (await owner.ExecuteAsync(files.Request(registration.Destination, item))).Items[0].Publication.Issue); files.AssertClean(publisher);
    }
}
