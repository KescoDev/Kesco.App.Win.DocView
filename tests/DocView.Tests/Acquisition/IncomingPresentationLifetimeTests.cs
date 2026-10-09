using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Acquisition;

public sealed class IncomingPresentationLifetimeTests
{
    [Fact]
    public async Task WatchBurstCoalescesOneRefreshAndCloseDrainsWatchAndRead()
    {
        var source = new Source(); var posts = new PostedContext();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var previous = SynchronizationContext.Current; AcquisitionViewModel model;
        try
        {
            SynchronizationContext.SetSynchronizationContext(posts);
            model = new(source, new(source, new Save(), delivery), 7, AcquisitionMode.NewDocument, null);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        await using (model)
        {
            model.StartWatching(); model.StartWatching();
            Assert.Equal(1, source.Watches); Assert.Single(posts.Pending);
            posts.Drain(); Assert.Equal(1, source.Reads); Assert.True(model.IsBusy);
            await model.DisposeAsync(); posts.Drain();
            Assert.True(source.WatchExited); Assert.True(source.Disposed); Assert.False(model.IsBusy);
            Assert.Equal(1, source.Reads);
        }
    }

    [Fact]
    public async Task LatePreviewCannotReplaceNewSelectionAndItsBorrowIsReleased()
    {
        var source = new Source(); var renderer = new Renderer();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, new Save(), delivery), 7, AcquisitionMode.NewDocument, null, renderer);
        var file = new IncomingFile(Guid.NewGuid(), "synthetic.png", 4, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "", "one");
        model.Selected = [file]; var preview = model.PreviewAsync();
        Assert.True(model.IsBusy); Assert.Equal(1, source.Holds);
        model.Selected = [file with { RelativeName = "other.png", Version = "two" }];
        renderer.Release.SetResult(new PageFrame(1, 1, 1, [0, 0, 0, 255], 0)); await preview;
        Assert.Null(model.Preview); Assert.Equal(0, source.Holds); Assert.Equal("two", model.Selected.Single().Version);
    }

    private sealed class PostedContext : SynchronizationContext
    {
        internal readonly Queue<(SendOrPostCallback Callback, object? State)> Pending = new();
        public override void Post(SendOrPostCallback d, object? state) => Pending.Enqueue((d, state));
        internal void Drain() { while (Pending.TryDequeue(out var next)) next.Callback(next.State); }
    }
    private sealed class Source : IIncomingFileSource
    {
        internal int Reads, Watches, Holds;
        internal bool WatchExited, Disposed;
        public async ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token)
        { Reads++; await Task.Delay(Timeout.Infinite, token); return new([], null); }
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
        { Holds++; return ValueTask.FromResult<IIncomingFileRead>(new Read(file, () => Holds--)); }
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
        {
            Watches++;
            try
            {
                for (int index = 0; index < 20; index++) yield return new(IncomingChangeKind.Changed, "synthetic.png");
                await Task.Delay(Timeout.Infinite, token);
            }
            finally { WatchExited = true; }
        }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        private sealed class Read(IncomingFile file, Action release) : IIncomingFileRead
        {
            public IncomingFile File => file;
            public Stream Content { get; } = new MemoryStream(new byte[] { 1, 2, 3, 4 }, false);
            public ValueTask DisposeAsync() { Content.Dispose(); release(); return ValueTask.CompletedTask; }
        }
    }
    private sealed class Save : IAcquisitionSaveConsumer
    {
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token) =>
            throw new InvalidOperationException("Notifications and preview cannot import.");
    }
    private sealed class Renderer : IIncomingPreviewRenderer
    {
        internal TaskCompletionSource<PageFrame> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ValueTask<PageFrame> RenderAsync(IIncomingFileRead source, int page, CancellationToken token) => new(Release.Task);
    }
}
