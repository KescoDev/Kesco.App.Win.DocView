using System.Diagnostics;
using DocView.Application;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

// Cold apphost startup must not compete with unrelated native/SQL fixtures.
// Concurrency inside the renderer is still exercised explicitly by the queued-cancellation test.
[Collection("Decoder processes")]
public sealed class ProcessRendererTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-process-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousMarkerRoot = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT");
    public ProcessRendererTests()
    {
        Directory.CreateDirectory(Path.Combine(directory, "0000"));
        FixtureCorpus.WritePdf(ArchiveImagePath.Resolve(directory, 1, "PDF"));
        FixtureCorpus.WritePdf(ArchiveImagePath.Resolve(directory, 9901, "PDF"));
        FixtureCorpus.WritePdf(ArchiveImagePath.Resolve(directory, 9902, "PDF"));
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", directory);
    }
    public void Dispose()
    { Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", previousMarkerRoot); Directory.Delete(directory, true); }
    private DocumentImage Image(int id = 1) => new(id, 1, "PDF", 3, [directory], 0);
    private static ProcessPageRenderer Renderer(bool stub = false) => new(Path.Combine(AppContext.BaseDirectory,
        stub ? "Stub" : "Worker", stub ? "DocView.ImagingFixtures.exe" : "DocView.Imaging.Worker.exe"), NullLogger<ProcessPageRenderer>.Instance,
        mismatchOutbox: new IsolatedNotices(),
        sourceAdmissionExecutable: Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"));
    private sealed class IsolatedNotices : IPageCountMismatchOutbox
    {
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    }

    [Fact]
    public async Task RealCacheProbeUsesAdmittedGenerationAfterPhysicalCopyChangesAndLeavesSourceUnchanged()
    {
        string path = ArchiveImagePath.Resolve(directory, 1, "PDF");
        byte[] before = await File.ReadAllBytesAsync(path); var image = Image() with { DeclaredBytes = before.Length };
        await using var renderer = Renderer(); var frame = await renderer.RenderAsync(image, 0, 100, 100, 0, default);
        Assert.NotNull(frame.SourceEvidence); Assert.True(await renderer.IsSourceCurrentAsync(image, frame, default));
        File.SetLastWriteTimeUtc(path, new DateTime(frame.SourceEvidence!.Stamp.LastWriteUtcTicks, DateTimeKind.Utc).AddSeconds(5));
        Assert.True(await renderer.IsSourceCurrentAsync(image, frame, default));
        Assert.False(await renderer.IsSourceCurrentAsync(image with { ArchiveRoots = [Path.Combine(directory, "another")] }, frame, default));
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
        File.Delete(path); Assert.True(await renderer.IsSourceCurrentAsync(image, frame, default));
        Assert.False(await renderer.IsSourceCurrentAsync(image with { SourceGeneration = Guid.NewGuid() }, frame, default));
    }

    [Fact]
    public async Task RealWorkerRendersRecoversFromBadFilesAndFallsBackToExistingCopy()
    {
        File.WriteAllText(ArchiveImagePath.Resolve(directory, 2, "PDF"), "malformed");
        await using var renderer = Renderer();
        await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(Image(2), 0, 600, 800, 0, default));
        await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(Image(3), 0, 600, 800, 0, default));
        var image = Image() with { ArchiveRoots = [Path.Combine(directory, "missing"), directory] };
        var page = await renderer.RenderAsync(image, 2, 600, 800, 0, default);
        Assert.Equal(3, page.PageCount); Assert.Equal(600, page.Width); Assert.Equal(800, page.Height);
        var rotated = await renderer.RenderAsync(image, 0, 800, 800, 1, default);
        Assert.Equal(800, rotated.Width); Assert.Equal(600, rotated.Height);
    }

    [Fact]
    public async Task CancellationKillsAnActiveChildAndNextCallRestartsIt()
    {
        await using var renderer = Renderer(stub: true);
        for (int i = 0; i < 2; i++)
        {
            using var cancellation = new CancellationTokenSource();
            string marker = ArchiveImagePath.Resolve(directory, 1, "PDF") + ".started";
            var task = renderer.RenderAsync(Image(), 0, 100, 100, 0, cancellation.Token);
            using var child = await WaitForStarted(marker);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.WaitAsync(TimeSpan.FromSeconds(8)));
            Assert.True(child.HasExited); File.Delete(marker);
        }
    }

    [Fact]
    public async Task CancellingQueuedRequestDoesNotTerminateTheActiveOwner()
    {
        await using var renderer = Renderer(stub: true); using var activeCancellation = new CancellationTokenSource();
        var active = renderer.RenderAsync(Image(), 0, 100, 100, 0, activeCancellation.Token);
        using var child = await WaitForStarted(ArchiveImagePath.Resolve(directory, 1, "PDF") + ".started");
        using var queuedCancellation = new CancellationTokenSource();
        var queued = renderer.RenderAsync(Image(2), 0, 100, 100, 0, queuedCancellation.Token);
        queuedCancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.False(child.HasExited);
        activeCancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        Assert.True(child.HasExited);
    }

    [Fact]
    public async Task BookkeepingMismatchAllowsReadButInvalidRangeAndFormatCannotChangeSource()
    {
        string path = ArchiveImagePath.Resolve(directory, 1, "PDF");
        byte[] before = await File.ReadAllBytesAsync(path);
        await using var renderer = Renderer();
        var sizeMismatch = await renderer.RenderAsync(Image() with { DeclaredBytes = before.Length + 1 }, 0, 100, 100, 0, default);
        Assert.Equal(3, sizeMismatch.PageCount);
        var countMismatch = await renderer.RenderAsync(Image() with { DeclaredPages = 4 }, 0, 100, 100, 0, default);
        Assert.Equal(3, countMismatch.PageCount);
        await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(Image(), 3, 100, 100, 0, default));
        string wrongFormat = ArchiveImagePath.Resolve(directory, 1, "TIF");
        await File.WriteAllBytesAsync(wrongFormat, before);
        await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(Image() with { Format = "TIF" }, 0, 100, 100, 0, default));
        var recovered = await renderer.RenderAsync(Image() with { DeclaredBytes = before.Length }, 0, 100, 100, 0, default);
        Assert.Equal(3, recovered.PageCount);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task DisposalCancelsAndObservesAnActiveChild()
    {
        var renderer = Renderer(stub: true);
        try
        {
            var active = renderer.RenderAsync(Image(), 0, 100, 100, 0, default);
            using var child = await WaitForStarted(ArchiveImagePath.Resolve(directory, 1, "PDF") + ".started");
            await renderer.DisposeAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
            Assert.True(child.HasExited);
        }
        finally { await renderer.DisposeAsync(); }
    }

    [Fact]
    public async Task DeadlineTerminatesUnresponsiveDecoderWithSanitizedError()
    {
        await using var renderer = Renderer(stub: true);
        var task = renderer.RenderAsync(Image(), 0, 100, 100, 0, default);
        using var child = await WaitForStarted(ArchiveImagePath.Resolve(directory, 1, "PDF") + ".started");
        var error = await Assert.ThrowsAsync<PreviewException>(() => task.WaitAsync(TimeSpan.FromSeconds(50)));
        Assert.Contains("без аппаратного ускорения", error.Message); Assert.DoesNotContain(directory, error.Message); Assert.True(child.HasExited);
        int lastPid = int.Parse(await File.ReadAllTextAsync(ArchiveImagePath.Resolve(directory, 1, "PDF") + ".started"));
        Assert.NotEqual(child.Id, lastPid);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(lastPid));
    }

    [Fact]
    public async Task NativePreviewCrashRetriesOnceOnCpuAndKeepsCpuForFutureRequests()
    {
        await using var renderer = Renderer(stub: true);
        var frame = await renderer.RenderAsync(Image(9901), 0, 100, 100, 0, default).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(new byte[] { 19, 73, 151, 255 }, frame.Pixels);
        string[] attempts = await File.ReadAllLinesAsync(ArchiveImagePath.Resolve(directory, 9901, "PDF") + ".attempts");
        Assert.Equal(2, attempts.Length); Assert.EndsWith(":auto", attempts[0]); Assert.EndsWith(":cpu", attempts[1]);
        var second = await renderer.RenderAsync(Image(9901), 0, 100, 100, 0, default).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(frame.Pixels, second.Pixels);
        attempts = await File.ReadAllLinesAsync(ArchiveImagePath.Resolve(directory, 9901, "PDF") + ".attempts");
        Assert.Equal(3, attempts.Length); Assert.Equal(attempts[1], attempts[2]);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        // CPU fixture has already sent its frame; disposal must terminate its remaining private pipe wait.
        await renderer.DisposeAsync().AsTask().WaitAsync(timeout.Token);
        foreach (string attempt in attempts) Assert.Throws<ArgumentException>(() => Process.GetProcessById(int.Parse(attempt.Split(':')[0])));
    }

    [Fact]
    public async Task SecondPreviewCrashFailsWithoutAnUnboundedRetryLoop()
    {
        await using var renderer = Renderer(stub: true);
        var error = await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(Image(9902), 0, 100, 100, 0, default).WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.DoesNotContain(directory, error.Message);
        string[] attempts = await File.ReadAllLinesAsync(ArchiveImagePath.Resolve(directory, 9902, "PDF") + ".attempts");
        Assert.Equal(2, attempts.Length); Assert.EndsWith(":auto", attempts[0]); Assert.EndsWith(":cpu", attempts[1]);
    }

    private static async Task<Process> WaitForStarted(string marker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (!File.Exists(marker) || new FileInfo(marker).Length == 0) await Task.Delay(20, timeout.Token);
        return Process.GetProcessById(int.Parse(await File.ReadAllTextAsync(marker, timeout.Token)));
    }
}
