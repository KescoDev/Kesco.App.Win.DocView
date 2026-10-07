using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests.Acquisition;

public sealed class AcquisitionWorkflowTests
{
    [Theory]
    [InlineData("_1007153045.tif", 2026, 2026, 10, 7, "")]
    [InlineData("scan_20261007153045.pdf", 2025, 2026, 10, 7, "scan")]
    [InlineData("20261007153045123.pdf", 2025, 2026, 10, 7, "")]
    public void ScanMetadataUsesEmbeddedDateRatherThanFilesystemDate(string name, int creationYear, int year, int month, int day, string description)
    {
        var parsed = ScanFileMetadata.Parse(name, creationYear); Assert.NotNull(parsed);
        Assert.Equal(new DateTime(year, month, day, 15, 30, 45), parsed.Value.Date); Assert.Equal(description, parsed.Value.Description);
    }
    [Theory]
    [InlineData("_0231153045.tif")]
    [InlineData("random.pdf")]
    [InlineData("scan_20261307153045.pdf")]
    public void MalformedScanDateReturnsFallbackInsteadOfInventingScanTime(string name) => Assert.Null(ScanFileMetadata.Parse(name, 2026));

    [Fact]
    public async Task PartialSourceFailureDoesNotSaveAndReleasesEveryEarlierHold()
    {
        var first = File("one.tif"); var second = File("two.tif"); var source = new FakeSource(first, second) { FailSecond = true }; var consumer = new FakeSave();
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new AcquisitionWorkflow(source, consumer, owner).ImportAsync(new(Guid.NewGuid(), 7, AcquisitionMode.NewDocument, null, [first, second]), default);
        Assert.Equal(DeliveryState.NotStarted, result.State); Assert.Equal(0, consumer.Calls); Assert.Equal(0, source.Held); Assert.Equal(1, source.Releases);
    }

    [Fact]
    public async Task SignedAddTargetIsRefusedBeforeOpeningAnySourceAndCancellationKeepsOriginal()
    {
        var file = File("one.tif"); var source = new FakeSource(file); var consumer = new FakeSave();
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var flow = new AcquisitionWorkflow(source, consumer, owner);
        var denied = await flow.ImportAsync(new(Guid.NewGuid(), 7, AcquisitionMode.AddToCurrent, new(11, 22, Guid.NewGuid(), true), [file]), default);
        Assert.Equal(DeliveryIssue.Invalid, denied.Issue); Assert.Equal(0, source.Opens);
        using var cancellation = new CancellationTokenSource(); consumer.BeforeSend = () => cancellation.Cancel();
        var cancelled = await flow.ImportAsync(new(Guid.NewGuid(), 7, AcquisitionMode.NewDocument, null, [file]), cancellation.Token);
        Assert.Equal(DeliveryState.Unknown, cancelled.State); Assert.Equal(0, source.Held); Assert.Equal(1, source.Releases);
    }

    [Fact]
    public async Task RealDirectoryReadinessDeniesIncompleteLockedAndReplacedVersionsThenHoldsAgainstDelete()
    {
        var root = Temp();
        try
        {
            var path = Path.Combine(root, "one.tif"); FileInfo initial;
            await System.IO.File.WriteAllBytesAsync(path, [1, 2, 3]); initial = new(path);
            await using var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid(), TimeSpan.FromMilliseconds(10));
            var row = Assert.Single((await source.ListAsync(null, default)).Items);
            Assert.Equal(DeliveryIssue.Busy, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.OpenReadyAsync(row, default))).Issue);
            await Task.Delay(25);
            await using (var held = await source.OpenReadyAsync(row, default))
            { Assert.Equal(3, held.Content.Length); Assert.Throws<IOException>(() => System.IO.File.Delete(path)); }
            var created = initial.CreationTimeUtc; var changed = initial.LastWriteTimeUtc;
            System.IO.File.Delete(path); await System.IO.File.WriteAllBytesAsync(path, [4, 5, 6]);
            System.IO.File.SetCreationTimeUtc(path, created); System.IO.File.SetLastWriteTimeUtc(path, changed);
            Assert.Equal(DeliveryIssue.SourceChanged, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.OpenReadyAsync(row, default))).Issue);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            { await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.OpenReadyAsync(row, default)); }
            System.IO.File.Delete(path);
            await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.OpenReadyAsync(row, default));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task LazyDirectoryPagesDoNotDropEqualDateFilesAndWatcherOverflowRequiresRescan()
    {
        var root = Temp();
        try
        {
            await using var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            for (int index = 0; index < 350; index++)
            { var path = Path.Combine(root, $"p{index:D4}.tif"); await System.IO.File.WriteAllBytesAsync(path, [1]); System.IO.File.SetCreationTimeUtc(path, new(2026, 10, 7, 1, 0, 0, DateTimeKind.Utc)); }
            await System.IO.File.WriteAllBytesAsync(Path.Combine(root, "excluded.png"), [1]);
            var all = new List<string>(); string? cursor = null;
            do { var page = await source.ListAsync(cursor, default); Assert.InRange(page.Items.Length, 1, 100); all.AddRange(page.Items.Select(x => x.RelativeName)); cursor = page.Continuation; } while (cursor is not null);
            Assert.Equal(350, all.Count); Assert.Equal(350, all.Distinct().Count());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)); bool overflow = false;
            await foreach (var value in source.ChangesAsync(deadline.Token)) { if (value.Kind == IncomingChangeKind.RescanRequired) { overflow = true; break; } }
            Assert.True(overflow);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task ScannerCancellationAfterNPagesAndDisconnectReleaseTransferredStreams()
    {
        var scanner = new SimulatedScannerSource(); using var cancellation = new CancellationTokenSource(); int received = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var page in scanner.ScanAsync(10, cancellation.Token))
            { await page.Content.DisposeAsync(); received++; if (received == 3) cancellation.Cancel(); }
        });
        Assert.Equal(3, received); scanner.FailAtPage = 2; int completed = 0;
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => { await foreach (var page in scanner.ScanAsync(5, default)) { await page.Content.DisposeAsync(); completed++; } });
        Assert.Equal(1, completed);
    }
    private static string Temp() { var root = Path.Combine(Path.GetTempPath(), "docview-b17-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); return root; }
    private static IncomingFile File(string name) => new(Guid.NewGuid(), name, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "Synthetic", Guid.NewGuid().ToString("N"));
    private sealed class FakeSource(params IncomingFile[] files) : IIncomingFileSource
    {
        internal int Held, Releases, Opens; internal bool FailSecond;
        public ValueTask<IncomingFilePage> ListAsync(string? cursor, CancellationToken token) => ValueTask.FromResult(new IncomingFilePage([.. files], null));
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Opens++; if (FailSecond && Opens == 2) throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed); Held++; return ValueTask.FromResult<IIncomingFileRead>(new Read(file, () => { Held--; Releases++; })); }
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token) { await Task.CompletedTask; yield break; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        private sealed class Read(IncomingFile file, Action release) : IIncomingFileRead
        { public IncomingFile File => file; public Stream Content { get; } = new MemoryStream(new byte[] { 1 }, writable: false); public async ValueTask DisposeAsync() { await Content.DisposeAsync(); release(); } }
    }
    private sealed class FakeSave : IAcquisitionSaveConsumer
    {
        internal int Calls; internal Action? BeforeSend;
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        { Calls++; BeforeSend?.Invoke(); token.ThrowIfCancellationRequested(); return ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-SAVE")); }
    }
}
