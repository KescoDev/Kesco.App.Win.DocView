using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task ThumbnailAdapterTimingMatchesViewerPixelsAndMeasuresRepeatedViewport()
    {
        string? configured = Environment.GetEnvironmentVariable("DOCVIEW_THUMBNAIL_BENCHMARK_FILE");
        string path = configured ?? Path.Combine(directory, "thumbnail-benchmark.tif");
        if (configured is null) FixtureCorpus.WriteTiff(path, 1024, 1536, 8);
        string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        var rows = new List<string> { "run,pages,editor_cold_ms,editor_warm_ms,viewer_cold_ms,viewer_warm_ms" };
        for (int run = 0; run < 5; run++)
        {
            await using var provider = Provider("benchmark-" + run);
            using var choice = provider.RegisterImport(path);
            await using var source = await provider.OpenImportAsync(choice.Selection, default);
            await using var viewer = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance, 1251);
            int count = Math.Min(8, source.NativePages.Length);
            var editorFrames = new List<PageFrame>(); var viewerFrames = new List<PageFrame>();
            var editorTimes = new List<double>(); var viewerTimes = new List<double>();
            // Alternate order to avoid systematically giving one side a colder OS source cache.
            async Task Editor()
            {
                for (int i = 0; i < count; i++)
                {
                    var watch = Stopwatch.StartNew();
                    editorFrames.Add(await provider.RenderThumbnailAsync(source, Page(source, i), 240, 320, default));
                    editorTimes.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            async Task Viewer()
            {
                for (int i = 0; i < count; i++)
                {
                    var watch = Stopwatch.StartNew();
                    viewerFrames.Add(await viewer.RenderPrivateAsync(new(path, i, 240, 320, ExpectedBytes: new FileInfo(path).Length,
                        ExpectedFormat: Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? "PDF" : "TIF", ExpectedPages: source.NativePages.Length, SourceCodePage: 1251,
                        Purpose: PageRenderPurpose.Thumbnail), default));
                    viewerTimes.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            if (run % 2 == 0) { await Editor(); await Viewer(); } else { await Viewer(); await Editor(); }
            for (int i = 0; i < count; i++)
            {
                Assert.Equal(PageRenderPurpose.Thumbnail, editorFrames[i].Purpose);
                Assert.Equal(viewerFrames[i].Pixels, editorFrames[i].Pixels);
            }
            rows.Add(string.Join(',', run, count, editorTimes[0].ToString("F3", CultureInfo.InvariantCulture),
                editorTimes.Skip(1).Sum().ToString("F3", CultureInfo.InvariantCulture), viewerTimes[0].ToString("F3", CultureInfo.InvariantCulture),
                viewerTimes.Skip(1).Sum().ToString("F3", CultureInfo.InvariantCulture)));
        }
        foreach (string row in rows) testOutput.WriteLine(row);
        string? output = Environment.GetEnvironmentVariable("DOCVIEW_THUMBNAIL_BENCHMARK_CSV");
        if (output is not null) await File.WriteAllLinesAsync(output, rows);
    }

    [Fact]
    public async Task BaseThumbnailsReuseOwnedWorkerAndPreserveColorCropAndRotation()
    {
        string path = Path.Combine(directory, "thumbnail-session.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var field = typeof(ProcessEditingArtifactProvider).GetField("worker", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var transport = field.GetValue(provider)!;
        var session = (ProcessPageRenderer)transport.GetType().GetField("previewSession", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(transport)!;
        var processField = typeof(ProcessPageRenderer).GetField("process", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var frame = await provider.RenderThumbnailAsync(source, Page(source), 48, 72, default);
        var owned = Assert.IsType<Process>(processField.GetValue(session));
        using var observer = Process.GetProcessById(owned.Id);
        foreach (var color in Enum.GetValues<DocView.Domain.EditingColorMode>())
        {
            var page = Page(source, 1) with { Color = color, Crop = new(8, 12, 32, 48), Transform = new(1) };
            var thumb = await provider.RenderThumbnailAsync(source, page, 48, 72, default);
            Assert.Same(owned, processField.GetValue(session)); Assert.Equal(PageRenderPurpose.Thumbnail, thumb.Purpose);
            Assert.True(thumb.Width > thumb.Height); Assert.Equal(thumb.Width * thumb.Height * 4, thumb.Pixels.Length);
        }
        await provider.DisposeAsync(); await observer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(observer.HasExited); Assert.Equal(PageRenderPurpose.Thumbnail, frame.Purpose);
    }
}
