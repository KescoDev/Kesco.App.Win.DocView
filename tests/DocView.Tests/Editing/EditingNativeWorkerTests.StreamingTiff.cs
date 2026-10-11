using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task StreamingTiffPdfRetainedWangUsesLayerWriterAndOpaquePayloadRequiresExplicitRemoval()
    {
        string path = Path.Combine(directory, "wang-output.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        string before = FileHash(path);
        string worker = Environment.GetEnvironmentVariable("DOCVIEW_A45_WORKER") ?? Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker,
            new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        using var choice = provider.RegisterImport(path); await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var authored = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        authored.LoadAnnotations(page.Id, await provider.ReadAnnotationsAsync(source, page, default));
        authored.AddAnnotation(page.Id, new(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(4, 8, 40, 32), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 6)), "Retained Wang note", true));
        await using var tiff = await provider.PrepareNativeOutputAsync(authored.Snapshot(), [source], default);
        var retained = new DocumentEditingState([Page(tiff)], EditingOutputFormat.Pdf);
        await using var pdf = await provider.PrepareNativeOutputAsync(retained.Snapshot(), [tiff], default);
        using (var independent = PdfDocument.Open(BoundedPreparedPath(pdf)))
            Assert.Contains(independent.GetPage(1).GetAnnotations(), a => a.Content == "Retained Wang note");
        Assert.Equal(before, FileHash(path));

        string opaque = Path.Combine(directory, "opaque-output.tif"); FixtureCorpus.WriteTiff(opaque, 64, 96, 1);
        using (var edit = Tiff.Open(opaque, "a"))
        {
            Assert.True(edit.SetDirectory(0));
            edit.MergeFieldInfo([new TiffFieldInfo((TiffTag)32932, -3, -3, TiffType.BYTE, FieldBit.Custom, true, true, "OIAN_MARK_ATTRIBUTES")], 1);
            Assert.True(edit.SetField((TiffTag)32932, 4, new byte[] { 1, 2, 3, 4 })); Assert.True(edit.RewriteDirectory());
        }
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, ReadWangTag(opaque));
        string opaqueHash = FileHash(opaque);
        using var opaqueChoice = provider.RegisterImport(opaque); await using var opaqueSource = await provider.OpenImportAsync(opaqueChoice.Selection, default);
        var opaquePage = Page(opaqueSource); var opaqueState = new DocumentEditingState([opaquePage], EditingOutputFormat.Pdf);
        int files = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length;
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(opaqueState.Snapshot(), [opaqueSource], default));
        Assert.Equal(files, Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length);
        opaqueState.ApplyOutputOptions([opaquePage.Id], new(Annotations: EditingAnnotationOutput.Remove));
        await using var removed = await provider.PrepareNativeOutputAsync(opaqueState.Snapshot(), [opaqueSource], default);
        VerifyStreamingPdf(opaque, BoundedPreparedPath(removed), [0]);
        Assert.Equal(opaqueHash, FileHash(opaque));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamingTiffPdfCancellationOrCloseAfterPartialWriteCleansOwnedOutput(bool close)
    {
        string path = Path.Combine(directory, "cancel.tif"); FixtureCorpus.WriteTiff(path, 1056, 1100, 1);
        string hash = FileHash(path); await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var state = new DocumentEditingState(Enumerable.Range(0, 200).Select(_ => Page(source)).ToArray(), EditingOutputFormat.Pdf);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var pending = provider.PrepareNativeOutputAsync(state.Snapshot(), [source], cancellation.Token);
        var wait = Stopwatch.StartNew();
        while (!Directory.EnumerateFiles(Path.Combine(directory, "work"), "*.pdf", SearchOption.AllDirectories).Any())
        { Assert.False(pending.IsCompleted, "Expected an observable partial PDF before cancellation."); Assert.True(wait.Elapsed < TimeSpan.FromSeconds(10)); await Task.Delay(5); }
        if (close) await provider.DisposeAsync(); else cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
        await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
        Assert.Equal(hash, FileHash(path));
    }

    [Fact]
    public void StreamingTiffPdfByteCapacityAndProfileAdmissionAreTypedAndLeaveSourceUnchanged()
    {
        string path = Path.Combine(directory, "capacity.tif"); FixtureCorpus.WriteTiff(path, 32, 48, 1);
        string hash = FileHash(path);
        var source = new DocView.Imaging.Contracts.NativeOutputSource(path, new FileInfo(path).Length, 1, hash);
        var page = new DocView.Imaging.Contracts.NativeEditingPage(0, 32, 48, 300, 300, Tiff: new(32, 48, 1, 300, 300, 2));
        var plan = new DocView.Imaging.Contracts.NativeOutputPlan([source], [new(0, page, new(0, 0, 32, 48), 0)], Path.Combine(directory, "limited.pdf"), MaximumBytes: 64);
        var failure = Assert.Throws<DocView.Imaging.UnsupportedDocumentFeaturesException>(() => DocView.Imaging.PdfDocumentOutputWriter.Prepare(plan));
        Assert.Equal(DocView.Imaging.Contracts.NativeOutputRefusal.OutputCapacity, failure.Reason); Assert.Equal(hash, FileHash(path));
        using (var edit = Tiff.Open(path, "a"))
        { Assert.True(edit.SetDirectory(0)); edit.SetField(TiffTag.ICCPROFILE, 4, new byte[] { 1, 2, 3, 4 }); Assert.True(edit.RewriteDirectory()); }
        var profilePlan = plan with { OutputPath = Path.Combine(directory, "profile.pdf"), MaximumBytes = 1_000_000,
            Sources = [source with { ExpectedBytes = new FileInfo(path).Length, Sha256 = FileHash(path) }] };
        var profile = Assert.Throws<DocView.Imaging.UnsupportedDocumentFeaturesException>(() => DocView.Imaging.PdfDocumentOutputWriter.Prepare(profilePlan));
        Assert.Equal(DocView.Imaging.Contracts.NativeOutputRefusal.TiffMetadata, profile.Reason); Assert.False(File.Exists(profilePlan.OutputPath));
    }

    [Fact]
    public async Task StreamingTiffPdfTypedWorkerRefusalRetainsOperationRequestAndMode()
    {
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path, DisableAnonymization = false });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        string path = Path.Combine(directory, "private-profile.tif"); FixtureCorpus.WriteTiff(path, 32, 48, 1);
        using (var edit = Tiff.Open(path, "a"))
        { Assert.True(edit.SetDirectory(0)); edit.SetField(TiffTag.ICCPROFILE, 4, new byte[] { 1, 2, 3, 4 }); Assert.True(edit.RewriteDirectory()); }
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(),
            Microsoft.Extensions.Logging.LoggerFactoryExtensions.CreateLogger<ProcessEditingArtifactProvider>(logging), 1251);
        using var registration = provider.RegisterImport(path); await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var state = new DocumentEditingState([Page(source)], EditingOutputFormat.Pdf); Guid operation = Guid.NewGuid();
        using (DiagnosticOperationScope.Begin(logging.CreateLogger("Output45"), operation))
            await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default));
        await source.DisposeAsync(); await provider.DisposeAsync(); await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("EditingSourceFileFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(operation, fields.GetProperty("OperationId").GetGuid());
        Assert.True(fields.GetProperty("RequestId").TryGetGuid(out _));
        Assert.Equal("Editing.PrepareNativeOutput", fields.GetProperty("Operation").GetString());
        Assert.Equal("TiffMetadata", fields.GetProperty("OutputRefusal").GetString());
        Assert.DoesNotContain(path, line); Assert.DoesNotContain("private-profile", line);
    }

    [Fact]
    public async Task StreamingTiffPdfPreservesBandsDescriptionPageOrderAndRejectsWrongPageOracle()
    {
        string path = Path.Combine(directory, "bands.tif");
        using (var edit = Tiff.Open(path, "w"))
            for (int page = 0; page < 3; page++)
            {
                edit.SetField(TiffTag.IMAGEWIDTH, 1056); edit.SetField(TiffTag.IMAGELENGTH, 1100);
                edit.SetField(TiffTag.SAMPLESPERPIXEL, 3); edit.SetField(TiffTag.BITSPERSAMPLE, 8);
                edit.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); edit.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
                edit.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); edit.SetField(TiffTag.COMPRESSION, Compression.LZW);
                edit.SetField(TiffTag.XRESOLUTION, 300d); edit.SetField(TiffTag.YRESOLUTION, 300d); edit.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
                edit.SetField(TiffTag.ROWSPERSTRIP, 32);
                if (page == 0) edit.SetField(TiffTag.IMAGEDESCRIPTION, "Description retained, not interpreted");
                byte[] row = new byte[1056 * 3];
                for (int y = 0; y < 1100; y++)
                {
                    for (int x = 0; x < 1056; x++) { row[x * 3] = (byte)(x + page * 70); row[x * 3 + 1] = (byte)y; row[x * 3 + 2] = (byte)(x + y); }
                    Assert.True(edit.WriteScanline(row, y));
                }
                Assert.True(edit.WriteDirectory());
            }
        string before = FileHash(path);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var state = new DocumentEditingState([Page(source, 2), Page(source, 0)], EditingOutputFormat.Pdf);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        var facts = VerifyStreamingPdf(path, BoundedPreparedPath(output), [2, 0]); Assert.Equal(2, facts.Length);
        using (var pdf = PdfDocument.Open(BoundedPreparedPath(output))) Assert.Equal(2, pdf.GetPage(1).GetImages().Count());
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => VerifyStreamingPdf(path, BoundedPreparedPath(output), [0, 2]));
        using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(BoundedPreparedPath(output), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        {
            var tags = pdf.Pages[1].Elements.GetDictionary("/DocViewSourceTags");
            var description = tags!.Elements.GetDictionary("/T270"); Assert.NotNull(description);
            Assert.Equal("Description retained, not interpreted\0", System.Text.Encoding.ASCII.GetString(description.Stream.UnfilteredValue));
        }
        var mark = new DocView.Imaging.Contracts.NativeArchiveReleaseMark(0x12345, 0x67890, 0xABCDE);
        await using var marked = await provider.PrepareMarkedNativeOutputAsync(state.Snapshot(), [source], mark, default);
        VerifyStreamingPdf(path, BoundedPreparedPath(marked), [2, 0]);
        using (var markedPdf = PdfDocument.Open(BoundedPreparedPath(marked))) Assert.EndsWith(mark.Value, markedPdf.Information.Keywords);
        Assert.Equal(before, FileHash(path));
    }

    [Theory]
    [InlineData(1, false, false, 0)]
    [InlineData(6, true, false, 1)]
    [InlineData(3, false, true, 3)]
    [InlineData(8, true, true, 2)]
    public async Task StreamingTiffPdfKeepsCropOrientationFlipAndRotation(int orientation, bool flipX, bool flipY, int turns)
    {
        string path = Path.Combine(directory, "transform.tif"); FixtureCorpus.WriteTiff(path, 80, 112, 1, orientation: orientation);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        state.Crop(page.Id, new(4, 8, 48, 64)); state.Rotate([page.Id], turns);
        // Use the public draft transformations, preserving their normal output transport.
        if (flipX) state.FlipHorizontal([page.Id]);
        if (flipY) state.FlipVertical([page.Id]);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        var original = await provider.RenderAsync(source, state.Snapshot().Pages[0], null, new(), 64, 64, default);
        var actual = await provider.RenderAsync(output, Page(output), null, new(), 64, 64, default);
        Assert.Equal(original.Width, actual.Width); Assert.Equal(original.Height, actual.Height);
        // TIFF and PDF use distinct interpolation. Compare stable interiors, not renderer byte equality at edges.
        Assert.Equal(original.Pixels.Length, actual.Pixels.Length);
        long difference = 0; int samples = 0;
        for (int y = 2; y < original.Height - 2; y++) for (int x = 2; x < original.Width - 2; x++)
            for (int channel = 0; channel < 3; channel++)
            { int i = (y * original.Width + x) * 4 + channel; difference += Math.Abs(original.Pixels[i] - actual.Pixels[i]); samples++; }
        Assert.InRange((double)difference / samples, 0, 8);
    }

    [A45ExistingFact]
    public async Task ExistingTiffPdfOutputRetainsEverySelectedSampleAndGeometry()
    {
        string route = Environment.GetEnvironmentVariable("DOCVIEW_A45_ROUTE")!;
        string evidence = Environment.GetEnvironmentVariable("DOCVIEW_A45_EVIDENCE")!;
        string worker = Environment.GetEnvironmentVariable("DOCVIEW_A45_WORKER") ?? Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        bool all = Environment.GetEnvironmentVariable("DOCVIEW_A45_ALL") == "1";
        var receipts = new List<object>(); bool success = true;
        using var json = JsonDocument.Parse(File.ReadAllText(route));
        foreach (var item in json.RootElement.GetProperty("Documents").EnumerateArray())
        {
            int id = item.GetProperty("Id").GetInt32(); string path = item.GetProperty("SourceFile").GetString()!;
            if (id is not (119 or 37314 or 37315 or 122 or 123 or 121)) continue;
            string before = FileHash(path); var clock = Stopwatch.StartNew(); string? failure = null; object[] facts = [];
            double importMs = 0, prepareMs = 0, copyMs = 0, readbackMs = 0;
            string? saved = null;
            try
            {
                await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker,
                    new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
                using var choice = provider.RegisterImport(path);
                var phase = Stopwatch.StartNew();
                await using var source = await provider.OpenImportAsync(choice.Selection, default);
                importMs = phase.Elapsed.TotalMilliseconds;
                int[] indices = all ? Enumerable.Range(0, source.NativePages.Length).ToArray() : [0];
                var state = new DocumentEditingState(indices.Select(index => Page(source, index)).ToArray(), EditingOutputFormat.Pdf);
                phase.Restart(); await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
                prepareMs = phase.Elapsed.TotalMilliseconds;
                saved = Path.Combine(evidence, $"document-{id}-{(all ? "all" : "selected")}.pdf");
                phase.Restart(); File.Copy(BoundedPreparedPath(output), saved, false); copyMs = phase.Elapsed.TotalMilliseconds;
                phase.Restart(); facts = VerifyStreamingPdf(path, saved, indices); readbackMs = phase.Elapsed.TotalMilliseconds;
            }
            catch (Exception error) { failure = error.ToString(); success = false; }
            bool unchanged = before == FileHash(path); Assert.True(unchanged);
            receipts.Add(new { Id = id, All = all, Success = failure is null, Failure = failure, Milliseconds = clock.Elapsed.TotalMilliseconds,
                WorkerExeSha256 = FileHash(worker), ImportMilliseconds = importMs, PreparationMilliseconds = prepareMs,
                EvidenceCopyMilliseconds = copyMs, IndependentReadbackMilliseconds = readbackMs,
                SourceUnchanged = unchanged, SourceSha256 = before, Output = saved, Facts = facts,
                PrivateWorkingFilesRemaining = Directory.Exists(Path.Combine(directory, "work")) ? Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length : 0 });
            File.WriteAllText(Path.Combine(evidence, "output-contract.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
        }
        Assert.NotEmpty(receipts); Assert.True(success, "See immutable output-contract.json for individual source failures.");
    }

    private static object[] VerifyStreamingPdf(string sourcePath, string outputPath, int[] indices)
    {
        using var tif = Tiff.Open(sourcePath, "r"); var facts = new List<object>();
        for (int page = 0; page < indices.Length; page++)
        {
            Assert.True(tif.SetDirectory((short)indices[page]));
            int width = tif.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = tif.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            double dx = tif.GetField(TiffTag.XRESOLUTION)[0].ToDouble(), dy = tif.GetField(TiffTag.YRESOLUTION)[0].ToDouble();
            int bits = tif.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt(), channels = tif.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt();
            int photo = tif.GetField(TiffTag.PHOTOMETRIC)[0].ToInt();
            if (channels != 3) { Assert.Equal(1, channels); Assert.Contains(bits, new[] { 1, 8 }); }
            Assert.Equal(1, tif.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt());
            int[]? tilePixels = null;
            if (tif.IsTiled()) { Assert.True((long)width * height < 12_000_000); tilePixels = new int[width * height]; Assert.True(tif.ReadRGBAImageOriented(width, height, tilePixels, Orientation.TOPLEFT)); }
            byte[] row = new byte[tif.ScanlineSize()]; int y = 0, bandCount = 0;
            using var expectedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var actualHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var input = File.OpenRead(outputPath);
            using var pdf = PdfDocument.Open(input); Assert.Equal(indices.Length, pdf.NumberOfPages);
            var actual = pdf.GetPage(page + 1); Assert.Equal(width * 72 / dx, actual.Width, 3); Assert.Equal(height * 72 / dy, actual.Height, 3);
            Assert.Empty(actual.GetAnnotations()); byte[] rgb = new byte[width * 3];
            foreach (var image in actual.GetImages())
            {
                bandCount++; Assert.Equal(width, image.WidthInSamples); Assert.True(image.HeightInSamples > 0);
                Assert.True(image.TryGetBytesAsMemory(out var samples));
                int sampleChannels = samples.Length / (width * image.HeightInSamples); Assert.Contains(sampleChannels, new[] { 1, 3 });
                Assert.Equal(width * image.HeightInSamples * sampleChannels, samples.Length);
                Assert.Equal(width * 72 / dx, image.BoundingBox.Width, 3); Assert.Equal(image.HeightInSamples * 72 / dy, image.BoundingBox.Height, 3);
                Assert.Equal(0, image.BoundingBox.Left, 3); Assert.Equal((height - y) * 72 / dy, image.BoundingBox.Top, 3);
                if (sampleChannels == 3) actualHash.AppendData(samples.Span);
                else
                {
                    byte[] normalized = new byte[width * 3];
                    for (int line = 0; line < image.HeightInSamples; line++)
                    {
                        for (int x = 0; x < width; x++) normalized[x * 3] = normalized[x * 3 + 1] = normalized[x * 3 + 2] = samples.Span[line * width + x];
                        actualHash.AppendData(normalized);
                    }
                }
                for (int local = 0; local < image.HeightInSamples; local++, y++)
                {
                    Assert.True(y < height);
                    if (tilePixels is null) Assert.True(tif.ReadScanline(row, y));
                    for (int x = 0; x < width; x++)
                    {
                        if (tilePixels is not null)
                        { int pixel = tilePixels[y * width + x]; rgb[x * 3] = (byte)Tiff.GetR(pixel); rgb[x * 3 + 1] = (byte)Tiff.GetG(pixel); rgb[x * 3 + 2] = (byte)Tiff.GetB(pixel); }
                        else if (bits == 8 && channels == 3) row.AsSpan(x * 3, 3).CopyTo(rgb.AsSpan(x * 3, 3));
                        else
                        {
                            int gray = bits == 1 ? ((row[x / 8] >> (7 - x % 8)) & 1) * 255 : row[x];
                            if (photo == 0) gray = 255 - gray;
                            rgb[x * 3] = rgb[x * 3 + 1] = rgb[x * 3 + 2] = (byte)gray;
                        }
                    }
                    expectedHash.AppendData(rgb);
                }
            }
            Assert.Equal(height, y); string expected = Convert.ToHexString(expectedHash.GetHashAndReset()), observed = Convert.ToHexString(actualHash.GetHashAndReset());
            Assert.Equal(expected, observed);
            facts.Add(new { SourcePage = indices[page], Width = width, Height = height, DpiX = dx, DpiY = dy,
                PdfWidth = actual.Width, PdfHeight = actual.Height, Bands = bandCount, RgbSha256 = observed, SamplesExact = true });
        }
        return facts.ToArray();
    }
    private static string FileHash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private string BoundedPreparedPath(IEditingArtifactLease output) => Assert.Single(
        Directory.EnumerateFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories),
        path => new FileInfo(path).Length == output.Bytes && FileHash(path).Equals(output.Sha256, StringComparison.OrdinalIgnoreCase));
    public sealed class A45ExistingFactAttribute : FactAttribute
    {
        public A45ExistingFactAttribute() { if (Environment.GetEnvironmentVariable("DOCVIEW_A45_ROUTE") is null) Skip = "Explicit existing stand corpus/evidence route required."; }
    }
}
