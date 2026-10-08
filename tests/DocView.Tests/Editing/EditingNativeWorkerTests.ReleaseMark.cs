using System.Security.Cryptography;
using System.Collections.Immutable;
using BitMiracle.LibTiff.Classic;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using PdfSharp.Pdf.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using DocView.Infrastructure;
using Xunit;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualArchiveMarkPreservesNativePagesAppearanceAnnotationsAndOriginal(bool pdf)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        string path = Path.Combine(directory, pdf ? "marked-source.pdf" : "marked-source.tif");
        if (pdf)
        {
            FixtureCorpus.WritePdf(path);
            using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
            document.Info.Keywords = "fixture keywords Ω";
            stream.Position = 0; stream.SetLength(0); document.Save(stream, false);
        }
        else FixtureCorpus.WriteTiff(path, 64, 96, 3);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path, deadline.Token));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, deadline.Token);
        var first = Page(source, 2); var second = Page(source, 0);
        var state = new DocumentEditingState([first, second], pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
        state.Crop(first.Id, pdf ? new(10, 20, 580, 760) : new(8, 12, 32, 48)); state.Rotate([first.Id], 1);
        state.LoadAnnotations(second.Id, await provider.ReadAnnotationsAsync(source, second, deadline.Token));
        state.AddAnnotation(second.Id, new(Guid.NewGuid(), null, EditingAnnotationKind.Note,
            pdf ? new(40, 100, 250, 50) : new(5, 10, 45, 25), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 8)), "synthetic mark note", true));
        var graph = state.Snapshot();
        await using var unmarked = await provider.PrepareNativeOutputAsync(graph, [source], deadline.Token);
        var mark = new NativeArchiveReleaseMark(0x12345, 0x67890, 0xABCDE);
        await using var output = await provider.PrepareMarkedNativeOutputAsync(graph, [source], mark, deadline.Token);
        Assert.Equal(unmarked.NativePages.ToArray(), output.NativePages.ToArray());
        for (int index = 0; index < output.NativePages.Length; index++)
        {
            var before = await provider.RenderAsync(unmarked, Page(unmarked, index), null, new(), 128, 128, deadline.Token);
            var after = await provider.RenderAsync(output, Page(output, index), null, new(), 128, 128, deadline.Token);
            Assert.Equal(before.Pixels, after.Pixels);
            var oldLayers = await provider.ReadAnnotationsAsync(unmarked, Page(unmarked, index), deadline.Token);
            var newLayers = await provider.ReadAnnotationsAsync(output, Page(output, index), deadline.Token);
            Assert.Equal(oldLayers.Marks.Select(m => (m.Kind, m.Text, m.Bounds)), newLayers.Marks.Select(m => (m.Kind, m.Text, m.Bounds)));
        }
        if (pdf)
        {
            using var result = UglyToad.PdfPig.PdfDocument.Open(PreparedPath(output));
            using var previous = UglyToad.PdfPig.PdfDocument.Open(PreparedPath(unmarked));
            Assert.EndsWith(mark.Value, result.Information.Keywords);
            for (int index = 1; index <= 2; index++)
            {
                Assert.Equal(previous.GetPage(index).Text, result.GetPage(index).Text);
                Assert.Equal(previous.GetPage(index).GetAnnotations().Select(a => a.Content), result.GetPage(index).GetAnnotations().Select(a => a.Content));
            }
        }
        else
        {
            using var result = Tiff.Open(PreparedPath(output), "r"); Assert.Equal(2, result.NumberOfDirectories());
            for (short index = 0; index < 2; index++) { Assert.True(result.SetDirectory(index)); Assert.Equal(mark.Value, result.GetField(TiffTag.IMAGEDESCRIPTION)[0].ToString()); }
        }
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path, deadline.Token)));
    }

    [Fact]
    public async Task InvalidMarkRefusesBeforeNativePreparationAndLeavesSourceOwned()
    {
        string path = Path.Combine(directory, "invalid-mark.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var graph = new DocumentEditingState([Page(source)], EditingOutputFormat.Tiff).Snapshot();
        foreach (var mark in new[] { new NativeArchiveReleaseMark(0, 1, 1), new NativeArchiveReleaseMark(1, 0, 1), new NativeArchiveReleaseMark(1, 1, 0), new NativeArchiveReleaseMark(1, 1, 1, "P") })
            await Assert.ThrowsAsync<ArgumentException>(() => provider.PrepareMarkedNativeOutputAsync(graph, [source], mark, default));
        Assert.True(await provider.IsCacheSourceCurrentAsync(source, default));
        Assert.Single(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task RepresentativeMarkedPdfRetainsRealBoundedWorkerCountersAndReadableImages()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = logs.Path, Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        string path = Path.Combine(directory, "large-mark.tif");
        using (var tiff = Tiff.Open(path, "w"))
        {
            byte[] row = new byte[2048 * 3]; var random = new Random(714);
            for (int page = 0; page < 2; page++)
            {
                tiff.SetField(TiffTag.IMAGEWIDTH, 2048); tiff.SetField(TiffTag.IMAGELENGTH, 2048);
                tiff.SetField(TiffTag.SAMPLESPERPIXEL, 3); tiff.SetField(TiffTag.BITSPERSAMPLE, 8);
                tiff.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); tiff.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
                tiff.SetField(TiffTag.COMPRESSION, Compression.NONE); tiff.SetField(TiffTag.ROWSPERSTRIP, 64);
                tiff.SetField(TiffTag.XRESOLUTION, 300d); tiff.SetField(TiffTag.YRESOLUTION, 300d); tiff.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
                for (int y = 0; y < 2048; y++) { random.NextBytes(row); Assert.True(tiff.WriteScanline(row, y)); }
                Assert.True(tiff.WriteDirectory());
            }
        }
        string hash; using (var file = File.OpenRead(path)) hash = Convert.ToHexString(SHA256.HashData(file));
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(),
            factory.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        using var choice = provider.RegisterImport(path); await using var source = await provider.OpenImportAsync(choice.Selection, deadline.Token);
        var graph = new DocumentEditingState([Page(source), Page(source, 1)], EditingOutputFormat.Pdf).Snapshot();
        await using var output = await provider.PrepareMarkedNativeOutputAsync(graph, [source], new(77, 22, 3), deadline.Token);
        using (var reopened = UglyToad.PdfPig.PdfDocument.Open(PreparedPath(output)))
        {
            Assert.Equal(2, reopened.NumberOfPages); Assert.Equal("00714D50-004D#D-0016-0003", reopened.Information.Keywords);
            for (int page = 1; page <= 2; page++) Assert.Single(reopened.GetPage(page).GetImages());
        }
        using (var file = File.OpenRead(path)) Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(file)));
        await output.DisposeAsync(); await source.DisposeAsync(); await provider.DisposeAsync(); await sink.DisposeAsync();
        var resources = logs.Lines.Where(line => line.Contains("Editing worker resources:", StringComparison.Ordinal));
        bool observed = false;
        foreach (string line in resources)
        {
            using var record = JsonDocument.Parse(line); var p = record.RootElement.GetProperty("Properties");
            if (p.GetProperty("Mode").GetString() != "--prepare-output-stdio") continue;
            Assert.True(p.GetProperty("MetricsAvailable").GetBoolean());
            long peak = p.GetProperty("PeakCommittedBytes").GetInt64(); Assert.InRange(peak, 1, 512L * 1024 * 1024);
            testOutput.WriteLine($"ArchiveMarkPeakCommittedBytes={peak}; CpuMs={p.GetProperty("CpuMs").GetInt64()}; OutputBytes={output.Bytes}"); observed = true;
        }
        Assert.True(observed);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("E")]
    public async Task FullPdfPassthroughAppendsMetadataWithoutLosingExistingKeywords(string transport)
    {
        string path = Path.Combine(directory, "keyword-source.pdf"); FixtureCorpus.WritePdf(path);
        using (var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (var document = PdfReader.Open(stream, PdfDocumentOpenMode.Modify))
        {
            document.Info.Keywords = "fixture existing Ω"; stream.Position = 0; stream.SetLength(0); document.Save(stream, false);
        }
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var graph = new DocumentEditingState(Enumerable.Range(0, 3).Select(index => Page(source, index)).ToImmutableArray(), EditingOutputFormat.Pdf).Snapshot();
        var mark = new NativeArchiveReleaseMark(int.MaxValue, 22, 3, transport);
        await using var output = await provider.PrepareMarkedNativeOutputAsync(graph, [source], mark, default);
        using var result = UglyToad.PdfPig.PdfDocument.Open(PreparedPath(output));
        Assert.Equal("fixture existing Ω " + mark.Value, result.Information.Keywords);
        using var original = UglyToad.PdfPig.PdfDocument.Open(path); Assert.Equal("fixture existing Ω", original.Information.Keywords);
    }

    [Fact]
    public async Task ProviderCloseRetainsOwnershipForExplicitRetryAfterLockRelease()
    {
        string path = Path.Combine(directory, "cleanup-source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        FileStream? locked = File.Open(PreparedPath(source), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            await Assert.ThrowsAsync<AggregateException>(() => provider.DisposeAsync().AsTask());
            Assert.Single(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
            locked.Dispose(); locked = null;
            await provider.DisposeAsync(); Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
            Assert.True(File.Exists(path));
        }
        finally { locked?.Dispose(); await provider.DisposeAsync(); }
    }
}
