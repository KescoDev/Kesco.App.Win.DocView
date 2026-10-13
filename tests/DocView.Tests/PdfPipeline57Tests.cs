using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class PdfPipeline57Tests
{
    [Fact]
    public async Task RealPdfWorkerReturnsBoundedCodecCountersOnBaseThumbnail()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-B57-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "document.pdf");
        try
        {
            FixtureCorpus.WritePdf(path);
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), NullLogger<ProcessPageRenderer>.Instance);
            var method = typeof(ProcessPageRenderer).GetMethod("RenderPrivateAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var request = new PageRequest(path, 0, 240, 320, 0, new FileInfo(path).Length, "PDF", 3, Purpose: PageRenderPurpose.Thumbnail);
            var frame = await (Task<PageFrame>)method.Invoke(renderer, [request, CancellationToken.None])!;
            Assert.Equal(PageRenderPurpose.Thumbnail, frame.Purpose);
            var counters = Assert.IsType<PdfPageDiagnostics>(frame.PdfDiagnostics); counters.Validate();
            Assert.Equal(1, counters.DocumentOpens); Assert.Equal("PdfPoints", frame.SourceGeometry!.Space);
        }
        finally { File.Delete(path); Directory.Delete(directory); }
    }
    [Theory]
    [InlineData(2, 0)]
    [InlineData(1, -1)]
    [InlineData(1, double.NaN)]
    [InlineData(1, 120001)]
    public void RejectsInvalidOptionalPdfCounters(int opens, double milliseconds)
        => Assert.Throws<InvalidDataException>(() => new PdfPageDiagnostics(opens, milliseconds, 0, 0).Validate());
}
