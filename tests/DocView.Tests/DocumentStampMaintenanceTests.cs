using System.Buffers.Binary;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentStampMaintenanceTests
{
    private static byte[] Bmp() { var bmp = new byte[58]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M'; return bmp; }
    [Fact]
    public async Task CreatePreservesOriginalSeparateBoundariesAndDuplicateIntentDoesNotWriteAgain()
    {
        var store = new Store(); var service = new DocumentStampMaintenanceService(store); var intent = Guid.NewGuid();
        var first = await service.SaveAsync(intent, 1, null, " RU ", " EN ", Bmp(), _ => Task.FromResult(true), default);
        Assert.Equal(StampMaintenanceOutcome.Completed, first.Outcome); Assert.Equal(12, first.StampId);
        Assert.Equal(new[] { "create", "rights", "rule", "ru", "en" }, store.Calls);
        Assert.Equal(first, await service.SaveAsync(intent, 1, null, "RU", "EN", Bmp(), _ => throw new Exception(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(intent, 2, null, "RU", "EN", Bmp(), _ => Task.FromResult(true), default));
        Assert.Equal(5, store.Calls.Count);
    }
    [Fact]
    public async Task ReplaceNeverChangesRightsOrRules()
    {
        var store = new Store(); var result = await new DocumentStampMaintenanceService(store).SaveAsync(Guid.NewGuid(), 1, 5, "RU", "EN", Bmp(), _ => Task.FromResult(true), default);
        Assert.Equal(5, result.StampId); Assert.Equal(new[] { "replace", "ru", "en" }, store.Calls);
    }
    [Theory]
    [InlineData("create", StampMaintenanceStage.None)]
    [InlineData("rights", StampMaintenanceStage.Catalog)]
    [InlineData("rule", StampMaintenanceStage.CreatorRights)]
    [InlineData("ru", StampMaintenanceStage.CreatorRule)]
    [InlineData("en", StampMaintenanceStage.RussianName)]
    public async Task FailureOrLostAcknowledgementPinsLastConfirmedStageAndCannotReplay(string failure, StampMaintenanceStage confirmed)
    {
        var store = new Store { Fail = failure }; var service = new DocumentStampMaintenanceService(store); var id = Guid.NewGuid();
        var result = await service.SaveAsync(id, 1, null, "RU", "EN", Bmp(), _ => Task.FromResult(true), default);
        Assert.Equal(StampMaintenanceOutcome.Unknown, result.Outcome); Assert.Equal(confirmed, result.Confirmed);
        int calls = store.Calls.Count; store.Fail = null;
        Assert.Equal(result, await service.SaveAsync(id, 1, null, "RU", "EN", Bmp(), _ => Task.FromResult(true), default)); Assert.Equal(calls, store.Calls.Count);
    }
    [Fact]
    public async Task RevokedAuthorityAfterInsertKeepsConfirmedIdentityWithoutRightsOrRetry()
    {
        var store = new Store(); int checks = 0;
        var result = await new DocumentStampMaintenanceService(store).SaveAsync(Guid.NewGuid(), 1, null, "RU", "EN", Bmp(), _ => Task.FromResult(++checks == 1), default);
        Assert.Equal(StampMaintenanceOutcome.Partial, result.Outcome); Assert.Equal(12, result.StampId); Assert.Equal(new[] { "create" }, store.Calls);
    }
    [Fact]
    public async Task InitialDenialAndCancellationIssueNoWrites()
    {
        var store = new Store(); var service = new DocumentStampMaintenanceService(store);
        Assert.Equal(StampMaintenanceOutcome.Refused, (await service.SaveAsync(Guid.NewGuid(), 1, null, "RU", "EN", Bmp(), _ => Task.FromResult(false), default)).Outcome);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SaveAsync(Guid.NewGuid(), 1, null, "RU", "EN", Bmp(), _ => Task.FromResult(true), cancelled.Token));
        Assert.Empty(store.Calls);
    }
    [Fact]
    public async Task CallerCannotMutateCapturedPixelsWhileAuthorityIsPending()
    {
        var store = new Store(); var signal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); byte[] bmp = Bmp();
        var operation = new DocumentStampMaintenanceService(store).SaveAsync(Guid.NewGuid(), 1, null, "RU", "EN", bmp, _ => signal.Task, default);
        bmp[0] = 0; signal.SetResult(true); await operation; Assert.Equal((byte)'B', store.FirstByte);
    }
    [Fact]
    public async Task RealWorkerBmpPreservesNativeGridDensityAndBottomUpPixels()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-A-StampBmp-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var provider = new ProcessEditingArtifactProvider(root, Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new Locations(), NullLogger<ProcessEditingArtifactProvider>.Instance);
            byte[] pixels = Enumerable.Range(0, 3 * 2 * 4).Select(x => (byte)x).ToArray();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            byte[] bmp = await provider.EncodeStampBmpAsync(new PageFrame(1, 3, 2, pixels, 0), 300, 600, deadline.Token);
            Assert.Equal(78, bmp.Length); Assert.Equal("BM", System.Text.Encoding.ASCII.GetString(bmp, 0, 2));
            Assert.Equal(3, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(18))); Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22)));
            Assert.Equal((int)Math.Round(300f / .0254), BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(38)));
            Assert.Equal((int)Math.Round(600f / .0254), BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(42)));
            Assert.Equal(pixels[12..], bmp[54..66]); Assert.Equal(pixels[..12], bmp[66..]);
            await Assert.ThrowsAsync<DocumentContentException>(() => provider.EncodeStampBmpAsync(new PageFrame(1, 4096, 4096, [], 0), 300, 300, deadline.Token));
        }
        finally { if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); }
    }
    private sealed class Locations : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocView.Domain.DocumentReadContext origin, int document, int image, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class Store : IDocumentStampMaintenanceStore
    {
        public List<string> Calls { get; } = []; public string? Fail; public byte FirstByte;
        private Task Call(string name) { Calls.Add(name); if (Fail == name) throw new IOException("controlled lost acknowledgement"); return Task.CompletedTask; }
        public Task<IReadOnlyList<StampMaintenanceCatalogItem>> ReadCatalogAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<StampMaintenanceCatalogItem>>([]);
        public async Task<int> CreateAsync(string name, string nameEn, byte[] bmp, CancellationToken token) { FirstByte = bmp[0]; await Call("create"); return 12; }
        public Task ReplaceAsync(int id, string name, string nameEn, byte[] bmp, CancellationToken token) => Call("replace");
        public Task SetCreatorRightsAsync(int id, int actor, CancellationToken token) => Call("rights");
        public Task AddCreatorRuleAsync(int id, int actor, CancellationToken token) => Call("rule");
        public Task SetNameAsync(int id, string name, bool english, CancellationToken token) => Call(english ? "en" : "ru");
    }
}
