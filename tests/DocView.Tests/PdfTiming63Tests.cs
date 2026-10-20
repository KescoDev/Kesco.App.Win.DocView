using System.Diagnostics;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class PdfTiming63Tests
{
    [Fact]
    public async Task ReboundSnapshotReusesPdfAcrossPageThumbnailAndRegionWithoutKeepingTheView()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-PdfTiming-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "document.pdf");
            FixtureCorpus.WritePdf(path);
            var budget = new SourceSnapshotBudget(new());
            using var snapshot = await SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget,
                Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), default);
            using var process = Process.GetCurrentProcess();
            using var decoder = new PageDecoder();
            var request = new PageRequest(path, 0, 200, 200);
            var expected = decoder.Render(request);
            // The source file can disappear: all three later requests borrow only the section.
            File.Delete(path);
            var first = decoder.Render(request with { Snapshot = snapshot.DuplicateInto(process) });
            var thumbnail = decoder.Render(request with
            { PageIndex = 1, Purpose = PageRenderPurpose.Thumbnail, Snapshot = snapshot.DuplicateInto(process) });
            var region = decoder.Render(request with
            { PageIndex = 2, Region = new(0, 0, 20, 20), Snapshot = snapshot.DuplicateInto(process) });
            var returned = decoder.Render(request with { Snapshot = snapshot.DuplicateInto(process) });
            Assert.Equal(expected.Pixels, first.Pixels);
            Assert.Equal(first.Pixels, returned.Pixels);
            Assert.Equal(1, first.PdfDiagnostics!.DocumentOpens);
            Assert.True(first.PdfDiagnostics.SourceReadCalls > 0);
            Assert.True(first.PdfDiagnostics.SourceReadBytes > 0);
            foreach (var frame in new[] { first, thumbnail, region, returned })
            {
                var timing = Assert.IsType<PdfPageDiagnostics>(frame.PdfDiagnostics);
                timing.Validate();
                Assert.NotNull(timing.SourceViewMilliseconds);
                Assert.NotNull(timing.SourceValidationMilliseconds);
                Assert.NotNull(timing.WorkerRenderMilliseconds);
                Assert.True(timing.WorkerRenderMilliseconds >= timing.SourceViewMilliseconds);
                Assert.True(timing.SourceReadCalls >= 0);
                Assert.True(timing.SourceReadBytes >= 0);
                if (frame != first) Assert.Equal(0, timing.DocumentOpens);
            }
            Assert.Equal(1, budget.SourceOpenCount);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(120001)]
    public void RefusesNonfiniteOrUnboundedSourceTimings(double value)
    {
        Assert.Throws<InvalidDataException>(() => new PdfPageDiagnostics(0, 0, 0, 0) { SourceViewMilliseconds = value }.Validate());
        Assert.Throws<InvalidDataException>(() => new PdfPageDiagnostics(0, 0, 0, 0) { SourceValidationMilliseconds = value }.Validate());
        Assert.Throws<InvalidDataException>(() => new PdfPageDiagnostics(0, 0, 0, 0) { WorkerRenderMilliseconds = value }.Validate());
    }

    [Fact]
    public void LegacyMissingTimingsRemainUnknownAndPartialReaderCountersAreRejected()
    {
        var legacy = new PdfPageDiagnostics(0, 0, 0, 0);
        legacy.Validate();
        Assert.Null(legacy.SourceViewMilliseconds);
        Assert.Null(legacy.SourceReadBytes);
        Assert.Throws<InvalidDataException>(() => (legacy with { SourceReadCalls = 1 }).Validate());
        Assert.Throws<InvalidDataException>(() => (legacy with { SourceReadCalls = -1, SourceReadBytes = 0 }).Validate());
    }
}
