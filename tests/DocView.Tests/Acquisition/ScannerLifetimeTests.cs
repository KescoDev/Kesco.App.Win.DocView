using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests.Acquisition;

public sealed class ScannerLifetimeTests
{
    [Fact]
    public async Task DiscoveryDoesNotCaptureAndDeviceChangeInvalidatesItems()
    {
        var device = new Device();
        await using var model = new ScannerViewModel(device, (_, _) => throw new InvalidOperationException());
        await SelectAsync(model);
        model.Device = model.Devices[1];
        Assert.Empty(model.Items); Assert.Null(model.Item); Assert.Equal(0, device.Captures);
        await model.ScanAsync(); Assert.Equal(0, device.Captures);
    }

    [Fact]
    public async Task ReviewOwnsCompleteOrderedBatchUntilCloseCancelsAndDrains()
    {
        var device = new Device();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool reviewExited = false;
        var model = new ScannerViewModel(device, async (batch, token) =>
        {
            Assert.Same(device.Batch, batch);
            Assert.Equal(new[] { 1, 3 }, batch.Files.Select(file => file.FirstPage));
            entered.SetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { Assert.False(device.Batch.Disposed); reviewExited = true; }
        });
        await SelectAsync(model); model.MaximumPages = "4"; model.Feed = ScannerFeedMode.DuplexFrontFirst;
        var running = model.ScanAsync(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(device.Request!.DpiX); Assert.Null(device.Request.DpiY);
        Assert.Equal(ScannerFeedMode.DuplexFrontFirst, device.Request.Feed);
        Assert.False(device.Batch.Disposed);
        await model.DisposeAsync(); await running;
        Assert.True(reviewExited); Assert.True(device.Batch.Disposed); Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task TransferFailureNeverOpensReviewAndDoesNotReuseOldItemsAfterRefresh()
    {
        var device = new Device { FailCapture = true }; int reviews = 0;
        await using var model = new ScannerViewModel(device, (_, _) => { reviews++; return Task.CompletedTask; });
        await SelectAsync(model); await model.ScanAsync();
        Assert.Equal(1, device.Captures); Assert.Equal(0, reviews);
        await model.RefreshAsync(); await model.ScanAsync(); Assert.Equal(1, device.Captures);
    }

    [Fact]
    public async Task FailedBatchCleanupBlocksAnotherCaptureAndCloseRetriesOwnedBatch()
    {
        var device = new Device(); device.Batch.FailCleanup = true;
        var model = new ScannerViewModel(device, (_, _) => Task.CompletedTask);
        await SelectAsync(model); await model.ScanAsync(); await model.ScanAsync();
        Assert.Equal(1, device.Captures); Assert.False(device.Batch.Disposed);
        device.Batch.FailCleanup = false; await model.DisposeAsync(); Assert.True(device.Batch.Disposed);
    }

    [Theory]
    [InlineData(ScannerFeedMode.Flatbed, 2)]
    [InlineData(ScannerFeedMode.DuplexFrontFirst, 3)]
    [InlineData(ScannerFeedMode.Feeder, 101)]
    public void InvalidPageLimitsAreRejectedBeforeDeviceAccess(ScannerFeedMode feed, int pages) =>
        Assert.False(new ScannerCapture("device", "item", pages, feed).IsValid());

    private static async Task SelectAsync(ScannerViewModel model)
    { await model.RefreshAsync(); model.Device = model.Devices[0]; await model.ReadItemsAsync(); model.Item = model.Items[0]; }
    private sealed class Device : IScannerDeviceAdapter
    {
        internal int Captures;
        internal bool FailCapture;
        internal ScannerCapture? Request;
        internal readonly Batch Batch = new();
        public ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<ScannerDevice>>([new("one", "one"), new("two", "two")]);
        public ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string deviceId, CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<ScannerItem>>([new("item", "item", 200, 200, true)]);
        public ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request, CancellationToken token)
        {
            Captures++; Request = request;
            if (FailCapture) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return ValueTask.FromResult<IScannerCaptureBatch>(Batch);
        }
    }
    private sealed class Batch : IScannerCaptureBatch
    {
        internal bool Disposed, FailCleanup;
        public IReadOnlyList<ScannerTransferFile> Files => [new("000.tif", 1, 2, 100), new("001.tif", 3, 2, 100)];
        public IIncomingFileSource Source => throw new InvalidOperationException("Lifetime test does not import.");
        public ValueTask DisposeAsync()
        { if (FailCleanup) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); Disposed = true; return ValueTask.CompletedTask; }
    }
}
