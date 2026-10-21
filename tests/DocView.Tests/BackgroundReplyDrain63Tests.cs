using System.Collections.Concurrent;
using System.Diagnostics;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class BackgroundReplyDrain63Tests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-background-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousRoot = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT");
    private readonly string? previousMode = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_DRAIN_MODE");
    private string FilePath => ArchiveImagePath.Resolve(directory, 9920, "PDF");
    private readonly SourceSnapshotBudget budget = new(new());
    private readonly Notices notices = new();
    private readonly CaptureLogger log = new();

    public BackgroundReplyDrain63Tests()
    {
        Directory.CreateDirectory(Path.Combine(directory, "0000")); FixtureCorpus.WritePdf(FilePath);
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", directory);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", previousRoot);
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_DRAIN_MODE", previousMode);
        Directory.Delete(directory, true);
    }

    private ProcessPageRenderer Renderer(string mode)
    {
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_DRAIN_MODE", mode);
        return new(Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe"), log,
            mismatchOutbox: notices, sourceBudget: budget,
            sourceAdmissionExecutable: Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"));
    }

    private DocumentImage Image(CancellationToken source = default) => new(9920, 1, "PDF", 3, [directory], 0,
        new FileInfo(FilePath).Length) { SourceLifetime = source };

    private async Task<Process> Warm(ProcessPageRenderer renderer, DocumentImage image)
    {
        var frame = await renderer.RenderAsync(image, 1, 16, 16, 0, default).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new byte[] { 19, 73, 151, 255 }, frame.Pixels);
        return Process.GetProcessById(int.Parse((await File.ReadAllLinesAsync(FilePath + ".attempts"))[0]));
    }

    private async Task Started()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!File.Exists(FilePath + ".started")) await Task.Delay(2, timeout.Token);
    }

    [Theory]
    [InlineData("prefix", false)]
    [InlineData("pixels", false)]
    [InlineData("prefix", true)]
    [InlineData("pixels", true)]
    public async Task SupersededPartialReplyIsDiscardedAndNextPageUsesTheSameWorker(string mode, bool region)
    {
        await using var renderer = Renderer(mode); var image = Image(); using var child = await Warm(renderer, image);
        using var supersession = new CancellationTokenSource();
        var pending = region
            ? renderer.RenderBackgroundRegionAsync(image, 0, 16, 16, 0, new(0, 0, 1, 1), supersession.Token, default)
            : renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0, supersession.Token, default);
        await Started();
        using var release = supersession.Token.Register(() => File.WriteAllText(FilePath + ".release", "ready"));
        supersession.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(child.HasExited);
        Assert.Contains(log.Rows, row => row.Contains("Obsolete background reply drained:"));
        var next = await renderer.RenderAsync(image, 2, 16, 16, 0, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new byte[] { 19, 73, 151, 255 }, next.Pixels);
        Assert.All(await File.ReadAllLinesAsync(FilePath + ".attempts"), pid => Assert.Equal(child.Id.ToString(), pid));
        Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(new FileInfo(FilePath).Length, budget.SourceReadBytes);
        Assert.Equal(0, notices.Count);
        await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes); Assert.True(child.HasExited);
    }

    [Theory]
    [InlineData("hang")]
    [InlineData("hang-pixels")]
    [InlineData("invalid")]
    [InlineData("error")]
    [InlineData("generation")]
    public async Task HungOrInvalidReplyCannotLeaveAReusableWorker(string mode)
    {
        await using var renderer = Renderer(mode); var image = Image(); using var child = await Warm(renderer, image);
        using var supersession = new CancellationTokenSource();
        var pending = renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0, supersession.Token, default);
        await Started(); supersession.Cancel(); File.WriteAllText(FilePath + ".release", "ready");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(child.HasExited); Assert.DoesNotContain(log.Rows, row => row.Contains("Obsolete background reply drained:"));
        var next = await renderer.RenderAsync(image, 2, 16, 16, 0, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, next.PageCount);
        Assert.NotEqual(child.Id.ToString(), (await File.ReadAllLinesAsync(FilePath + ".attempts"))[^1]);
        Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(0, notices.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequiredOrSourceCancellationStillTerminatesTheActiveBackgroundWorker(bool sourceCancellation)
    {
        using var required = new CancellationTokenSource();
        await using var renderer = Renderer("hang"); var image = Image(sourceCancellation ? required.Token : default);
        using var child = await Warm(renderer, image); using var supersession = new CancellationTokenSource();
        var pending = renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0, supersession.Token,
            sourceCancellation ? default : required.Token);
        await Started(); supersession.Cancel(); required.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(child.HasExited); Assert.DoesNotContain(log.Rows, row => row.Contains("Obsolete background reply drained:"));
        await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task QueuedSupersessionDoesNotDispatchOrTerminateTheOtherRequest()
    {
        await using var renderer = Renderer("hang"); var image = Image(); using var child = await Warm(renderer, image);
        using var active = new CancellationTokenSource();
        var first = renderer.RenderAsync(image, 0, 16, 16, 0, active.Token); await Started();
        using var supersession = new CancellationTokenSource();
        var queued = renderer.RenderBackgroundThumbnailAsync(image, 2, 16, 16, 0, supersession.Token, default);
        supersession.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(child.HasExited); Assert.Equal(2, (await File.ReadAllLinesAsync(FilePath + ".attempts")).Length);
        active.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(child.HasExited);
    }

    [Fact]
    public async Task SupersessionAfterGateAcquisitionBeforeTransferPreservesTheWarmWorker()
    {
        await using var renderer = Renderer("hang"); var image = Image(); using var child = await Warm(renderer, image);
        using var supersession = new CancellationTokenSource();
        // The command scope is entered with the gate held, before handle duplication or any stream write.
        log.EnterScope = () => { log.EnterScope = null; supersession.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0,
            supersession.Token, default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(child.HasExited); Assert.False(File.Exists(FilePath + ".started"));
        Assert.Single(await File.ReadAllLinesAsync(FilePath + ".attempts"));
        Assert.Contains(log.Rows, row => row.Contains("Obsolete background request canceled before dispatch:"));
        var next = await renderer.RenderAsync(image, 2, 16, 16, 0, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, next.PageCount);
        Assert.All(await File.ReadAllLinesAsync(FilePath + ".attempts"), pid => Assert.Equal(child.Id.ToString(), pid));
        Assert.Equal(1, budget.SourceOpenCount);
    }

    [Fact]
    public async Task TransferredButUnsentHandleStillRequiresWorkerTeardown()
    {
        await using var renderer = Renderer("hang"); var image = Image(); using var child = await Warm(renderer, image);
        using var supersession = new CancellationTokenSource();
        log.Written = row =>
        {
            if (row.Contains("Decoder snapshot transferred:")) { log.Written = null; supersession.Cancel(); }
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0,
            supersession.Token, default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(child.HasExited); Assert.False(File.Exists(FilePath + ".started"));
        Assert.Single(await File.ReadAllLinesAsync(FilePath + ".attempts"));
        await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task RendererDisposalPreemptsGraceAndReleasesTheLastSourceBorrow()
    {
        await using var renderer = Renderer("hang-pixels"); var image = Image(); using var child = await Warm(renderer, image);
        using var supersession = new CancellationTokenSource();
        var pending = renderer.RenderBackgroundThumbnailAsync(image, 0, 16, 16, 0, supersession.Token, default);
        await Started(); supersession.Cancel();
        await renderer.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.True(child.HasExited); Assert.Equal(0, budget.ReservedBytes);
        Assert.DoesNotContain(log.Rows, row => row.Contains("Obsolete background reply drained:"));
    }

    [Fact]
    public void RequiredCancellationInterruptsTheGraceTokenSynchronously()
    {
        using var required = new CancellationTokenSource(); using var supersession = new CancellationTokenSource();
        using var drain = new BackgroundReplyDrain(required.Token, supersession.Token, allowed: true);
        drain.RequestFlushed(); supersession.Cancel(); required.Cancel();
        Assert.True(drain.TransportToken.IsCancellationRequested);
    }

    private sealed class Notices : IPageCountMismatchOutbox
    {
        internal int Count;
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Count++; return Task.CompletedTask; }
    }
    private sealed class CaptureLogger : ILogger<ProcessPageRenderer>
    {
        internal ConcurrentQueue<string> Rows { get; } = new();
        internal Action? EnterScope;
        internal Action<string>? Written;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull { EnterScope?.Invoke(); return null; }
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
        { string row = format(state, error); Rows.Enqueue(row); Written?.Invoke(row); }
    }
}
