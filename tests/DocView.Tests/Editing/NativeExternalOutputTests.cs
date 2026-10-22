using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class NativeExternalOutputTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-NativeOverlays-" + Guid.NewGuid().ToString("N"));
    public NativeExternalOutputTests() => Directory.CreateDirectory(root);
    public void Dispose()
    {
        string target = Path.GetFullPath(root), temporary = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(target).StartsWith("DocView-NativeOverlays-", StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid owned overlay test cleanup root.");
        Directory.Delete(target, true);
    }
    private ProcessEditingArtifactProvider Provider() => new(Path.Combine(root, "work"),
        Environment.GetEnvironmentVariable("DOCVIEW_A64_OVERLAY_WORKER") ?? Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
        new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
    private static EditingPage Page(IEditingArtifactLease source, int index = 0, int turns = 0) =>
        new(Guid.NewGuid(), source.Id, index, source.NativePages[index], new(turns), source.NativePages[index].Bounds);
    private string PreparedPath(IEditingArtifactLease output) => Directory.EnumerateFiles(Path.Combine(root, "work"), "*", SearchOption.AllDirectories)
        .First(path => new FileInfo(path).Length == output.Bytes && Hash(path) == output.Sha256);
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task CapturedExternalOutputPreservesRealEdgesReorderAndStoredPlusUserRotation(bool pdf)
    {
        string path = Path.Combine(root, "source.tif"); WriteTiff(path, 83, 61, 2); string original = Hash(path);
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var marked = Page(source, 0, turns: 1); var unmarked = Page(source, 1);
        var state = new DocumentEditingState([marked, unmarked], pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
        state.Rotate([marked.Id], 1); state.Shift(unmarked.Id, -1);
        byte[] artwork = StampBmp();
        var capture = new NativeExternalPageOverlays(new(83, 61, 300, 300), [new(new(10, 20, 90, 0), false, artwork)], false);
        var pending = provider.PrepareNativeOutputAsync(state.Snapshot(), [source], ImmutableDictionary<Guid, NativeExternalPageOverlays>.Empty.Add(marked.Id, capture), default);
        // The provider must own a defensive copy before the asynchronous worker starts reading.
        Array.Fill(artwork, (byte)0, 54, artwork.Length - 54);
        await using var output = await pending;
        Assert.Equal(2, output.NativePages.Length);
        PageFrame markedFrame = await Frame(provider, output, 1, pdf ? 830 : 83, pdf ? 610 : 61);
        PageFrame unmarkedFrame = await Frame(provider, output, 0, pdf ? 830 : 83, pdf ? 610 : 61);
        // Authored bitmap quarter centers, independently mapped: undo stored90 then apply total user graph180.
        Color(markedFrame, 58.0 / 83, 15.0 / 61, 255, 0, 0);
        Color(markedFrame, 58.0 / 83, 27.0 / 61, 0, 255, 0);
        Color(markedFrame, 50.0 / 83, 15.0 / 61, 0, 0, 255);
        Color(markedFrame, 50.0 / 83, 27.0 / 61, 255, 255, 0);
        Color(unmarkedFrame, 58.0 / 83, 15.0 / 61, 255, 255, 255);
        Color(markedFrame, .005, .5, 0, 0, 0); Color(markedFrame, .5, .005, 0, 0, 0);
        if (!pdf)
        {
            using var independent = Tiff.Open(PreparedPath(output), "r")!; Assert.True(independent.SetDirectory(1));
            int[] samples = new int[83 * 61]; Assert.True(independent.ReadRGBAImageOriented(83, 61, samples, Orientation.TOPLEFT));
            Assert.Equal(255, Tiff.GetR(samples[15 * 83 + 58])); Assert.Equal(0, Tiff.GetG(samples[15 * 83 + 58]));
            Assert.Equal(0, Tiff.GetR(samples[30 * 83])); Assert.Equal(0, Tiff.GetR(samples[40]));
        }
        var finished = new DocumentEditingState(Enumerable.Range(0, output.NativePages.Length).Select(i => Page(output, i)),
            pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
        await using var repeated = await provider.PrepareNativeOutputAsync(finished.Snapshot(), [output], default);
        Assert.Equal(output.Sha256, repeated.Sha256); // No captured raw overlay is reapplied to finished input.
        Assert.Equal(original, Hash(path));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task AnnulledExternalOutputSurvivesStampRemoveIndependently(bool pdf)
    {
        string path = Path.Combine(root, "annulled.tif"); WriteTiff(path, 400, 300, 1);
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
        state.SetStampOutput([page.Id], EditingStampOutput.Remove);
        var overlays = new NativeExternalPageOverlays(new(400, 300, 300, 300), [new(new(20, 20, 0, 0), false, StampBmp())], true);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source],
            ImmutableDictionary<Guid, NativeExternalPageOverlays>.Empty.Add(page.Id, overlays), default);
        var frame = await Frame(provider, output, 0, 400, 300);
        int red = 0, green = 0;
        for (int i = 0; i < frame.Pixels.Length; i += 4)
        {
            if (frame.Pixels[i + 2] > frame.Pixels[i + 1] + 30 && frame.Pixels[i + 2] > frame.Pixels[i] + 30) red++;
            if (frame.Pixels[i + 1] > frame.Pixels[i + 2] + 50 && frame.Pixels[i + 1] > frame.Pixels[i] + 50) green++;
        }
        Assert.True(red > 20); Assert.Equal(0, green);
        Color(frame, .99999, .5, 0, 0, 0); Color(frame, .5, .99999, 0, 0, 0);
    }

    [Fact]
    public async Task NativePdfExternalOutputRetainsVectorTextAndNoteThroughIntrinsicRotationAndCropBox()
    {
        string path = Path.Combine(root, "vector.pdf"); WritePdf(path); string original = Hash(path);
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); Assert.Equal(240, page.Geometry.Width); Assert.Equal(160, page.Geometry.Height);
        var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        state.Crop(page.Id, new(10, 20, 200, 130)); state.Rotate([page.Id], 1);
        var space = StampGeometry.PdfPageSpace(240, 160);
        var overlays = new NativeExternalPageOverlays(space, [new(new(100, 100, 90, 0), false, StampBmp())], false);
        var mark = new NativeArchiveReleaseMark(101, 102, 103, "E");
        await using var output = await provider.PrepareMarkedNativeOutputAsync(state.Snapshot(), [source], mark,
            ImmutableDictionary<Guid, NativeExternalPageOverlays>.Empty.Add(page.Id, overlays), default);
        using var before = PdfDocument.Open(path); using var actual = PdfDocument.Open(PreparedPath(output));
        var result = actual.GetPage(1); Assert.Contains("BASE_VECTOR_64", result.Text); Assert.NotEmpty(result.Paths);
        Assert.Equal(before.GetPage(1).Letters.Select(l => l.Value), result.Letters.Where(l => l.Value != "").Select(l => l.Value));
        Assert.Equal(130, result.Width, 3); Assert.Equal(200, result.Height, 3);
        var note = Assert.Single(result.GetAnnotations()); Assert.Equal("KEEP_NOTE_64", note.Content); Assert.True(note.HasNormalAppearance);
        Assert.Single(result.GetImages()); Assert.EndsWith(mark.Value, actual.Information.Keywords);
        var frame = await Frame(provider, output, 0, 650, 1000);
        Color(frame, 27.4775 / 130, 26.9369 / 200, 255, 0, 0);
        Assert.Equal(original, Hash(path));
    }

    [Fact]
    public async Task NativeTiffExternalInternalMarkUsesTheCapturedFixedArtwork()
    {
        string path = Path.Combine(root, "internal.tif"); WriteTiff(path, 400, 300, 1, dpi: 96);
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var artwork = await new EmbeddedInternalMarkArtwork().ReadAsync(default);
        var layer = new EncodedStampLayer(new(20, 20, 0, 0), true, artwork);
        var space = new StampPageSpace(400, 300, 96, 96);
        var baseFrame = await Frame(provider, source, 0, 400, 300);
        async IAsyncEnumerable<EncodedStampLayer> Layers() { yield return layer; await Task.CompletedTask; }
        var expected = await provider.ComposeStampsAsync(baseFrame, space, new(1, 0, 0, 1, 0, 0), 1, Layers(), default);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source],
            ImmutableDictionary<Guid, NativeExternalPageOverlays>.Empty.Add(page.Id, new(space, [layer], false)), default);
        Assert.Equal(expected.Pixels, (await Frame(provider, output, 0, 400, 300)).Pixels);
    }

    [Theory]
    [InlineData(16)] [InlineData(64)]
    public void NativeTiffExternalPreserveRefusesPrecisionLossBeforeOutputCreation(int bits)
    {
        string path = Path.Combine(root, "precision.tif"); WriteTiff(path, 11, 13, 1, bits);
        string target = Path.Combine(root, "forbidden.tif");
        var native = new NativeEditingPage(0, 11, 13, 300, 300, Tiff: new(11, 13, 1, 300, 300, 2));
        var overlays = new NativeExternalPageOverlays(new(11, 13, 300, 300), [], true);
        var page = new NativeOutputPage(0, native, new(0, 0, 11, 13), 0) { ExternalOverlays = overlays };
        var plan = new NativeOutputPlan([new(path, new FileInfo(path).Length, 1, Hash(path))], [page], target, Format: "TIF");
        var renderer = new SkiaNativeOutputOverlays((encoded, internalMark, ct) => StampBitmapDecoder.Decode(encoded, internalMark, ct, new SkiaPngRasterDecoder()));
        var error = Assert.Throws<UnsupportedDocumentFeaturesException>(() => TiffDocumentOutputWriter.Prepare(plan, externalRenderer: renderer));
        Assert.Equal(NativeOutputRefusal.TiffSamples, error.Reason); Assert.False(File.Exists(target));
    }

    [Fact]
    public void NativePdfOverlayOwnsPixelsAcrossCompactingGcBeforeDocumentClose()
    {
        int decoded = 0; bool compacted = false; var png = new SkiaPngRasterDecoder();
        var renderer = new SkiaNativeOutputOverlays((encoded, internalMark, ct) =>
        {
            var bitmap = StampBitmapDecoder.Decode(encoded, internalMark, ct, png);
            // Two preflight decodes, then first DrawImage; fourth decode occurs before EndPage/Close.
            if (++decoded == 4)
            {
                var churn = Enumerable.Range(0, 2048).Select(_ => new byte[1024]).ToArray();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.KeepAlive(churn); compacted = true;
            }
            return bitmap;
        });
        var space = StampGeometry.PdfPageSpace(120, 80);
        var overlays = new NativeExternalPageOverlays(space,
            [new(new(50, 40, 0, 0), false, StampBmp()), new(new(150, 100, 0, 0), false, StampBmp())], false);
        byte[] pdf = renderer.CreatePdf(overlays, 120, 80, default); Assert.True(compacted); Assert.Equal(4, decoded);
        string path = Path.Combine(root, "gc-owned-overlay.pdf"); File.WriteAllBytes(path, pdf);
        using var decoder = new PageDecoder(); var frame = decoder.Render(new(path, 0, 1200, 800));
        Color(frame, 54.0 / space.Width, 42.5 / space.Height, 255, 0, 0);
        Color(frame, 154.0 / space.Width, 102.5 / space.Height, 255, 0, 0);
    }

    [Fact]
    public void NativeExternalProtocolRejectsOversizedOrAmbiguousPayloadsBeforeReadingArtwork()
    {
        Assert.Throws<ArgumentException>(() => NativeOutputProtocol.Validate(new NativeOutputBegin(Path.Combine(root, "o.tif"), 1, 1, 100, "TIF")
        { OverlayPageCount = 1, OverlayEncodedBytes = NativeOutputProtocol.MaximumOverlayEncodedBytes + 1 }));
        Assert.Throws<ArgumentException>(() => NativeOutputProtocol.Validate(new NativeOutputInput("Stamp", Stamp:
            new(new(0, 0, 0, 0), false, StampBitmapProtocol.MaximumEncodedBytes + 1))));
        var page = new NativeOutputPage(0, new(0, 10, 10, 300, 300, Tiff: new(10, 10, 1, 300, 300, 2)), new(0, 0, 10, 10), 0)
        { ExternalOverlays = new(new(10, 10, 300, 300), [], true) };
        Assert.Throws<InvalidDataException>(() => NativeOutputProtocol.Validate(new NativeOutputInput("Pages", Pages: [page])));
        string json = System.Text.Json.JsonSerializer.Serialize(new NativeOutputInput("Pages", Pages: [page with { RemovedOrdinals = [], Edits = [] }]));
        Assert.DoesNotContain("ExternalOverlays", json); Assert.DoesNotContain("Encoded", json);
    }

    private static Task<PageFrame> Frame(ProcessEditingArtifactProvider provider, IEditingArtifactLease source, int index, int width, int height) =>
        provider.RenderAsync(source, Page(source, index), null, new(), width, height, default);
    private static void Color(PageFrame frame, double x, double y, int red, int green, int blue)
    {
        int offset = (Math.Clamp((int)(y * frame.Height), 0, frame.Height - 1) * frame.Width + Math.Clamp((int)(x * frame.Width), 0, frame.Width - 1)) * 4;
        Assert.InRange(Math.Abs(frame.Pixels[offset] - blue), 0, 35); Assert.InRange(Math.Abs(frame.Pixels[offset + 1] - green), 0, 35);
        Assert.InRange(Math.Abs(frame.Pixels[offset + 2] - red), 0, 35); Assert.Equal(255, frame.Pixels[offset + 3]);
    }
    private static void WriteTiff(string path, int width, int height, int pages, int bits = 8, int dpi = 300)
    {
        using var file = Tiff.Open(path, "w")!;
        for (int page = 0; page < pages; page++)
        {
            file.SetField(TiffTag.IMAGEWIDTH, width); file.SetField(TiffTag.IMAGELENGTH, height); file.SetField(TiffTag.BITSPERSAMPLE, bits);
            file.SetField(TiffTag.SAMPLESPERPIXEL, 1); file.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISBLACK); file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            file.SetField(TiffTag.COMPRESSION, Compression.NONE); file.SetField(TiffTag.ROWSPERSTRIP, 5); file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
            file.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH); file.SetField(TiffTag.XRESOLUTION, (double)dpi); file.SetField(TiffTag.YRESOLUTION, (double)dpi);
            for (int y = 0; y < height; y++)
            {
                byte[] row = new byte[width * bits / 8];
                for (int x = 0; x < width; x++) if (x != width - 1 && y != height - 1) Array.Fill(row, (byte)255, x * bits / 8, bits / 8);
                Assert.True(file.WriteScanline(row, y));
            }
            Assert.True(file.WriteDirectory());
        }
    }
    private static byte[] StampBmp()
    {
        const int width = 24, height = 16, stride = width * 3; byte[] data = new byte[54 + stride * height];
        void I(int offset, int value) => BitConverter.GetBytes(value).CopyTo(data, offset);
        data[0] = 66; data[1] = 77; I(2, data.Length); I(10, 54); I(14, 40); I(18, width); I(22, height); data[26] = 1; data[28] = 24;
        I(34, stride * height); I(38, 11811); I(42, 11811);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int at = 54 + (height - 1 - y) * stride + x * 3;
            bool border = x == 0 || y == 0 || x == width - 1 || y == height - 1;
            (byte r, byte g, byte b) = border ? ((byte)255, (byte)255, (byte)255) : y < 8 ? x < 12 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)255, (byte)0) :
                x < 12 ? ((byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)0);
            data[at] = b; data[at + 1] = g; data[at + 2] = r;
        }
        return data;
    }
    private static void WritePdf(string path)
    {
        const string content = "0 0 0 RG 35 50 130 210 re S\nBT /F1 12 Tf 60 100 Td (BASE_VECTOR_64) Tj ET\n";
        const string appearance = "1 1 0 rg 0 0 20 20 re f\n";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [10 20 210 320] /CropBox [30 40 190 280] /Rotate 90 /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R /Annots [6 0 R] >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /Annot /Subtype /Text /Rect [45 55 65 75] /Contents (KEEP_NOTE_64) /F 4 /AP << /N 7 0 R >> >>",
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources << >> /Length {Encoding.ASCII.GetByteCount(appearance)} >>\nstream\n{appearance}endstream"];
        using var file = File.Create(path); var offsets = new long[objects.Length + 1];
        void Write(string value) => file.Write(Encoding.ASCII.GetBytes(value));
        Write("%PDF-1.4\n"); for (int i = 0; i < objects.Length; i++) { offsets[i + 1] = file.Position; Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        long xref = file.Position; Write($"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1)) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new InvalidOperationException("Imported synthetic sources must not read archive metadata.");
    }
}
