using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using PageRequest = DocView.Imaging.Contracts.PageRequest;
using DocView.Imaging.Rasterization;
using SkiaSharp;
using System.IO.Compression;

namespace DocView.Tests;

public sealed class UnusualDocumentReadTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Unusual-" + Guid.NewGuid().ToString("N"));
    public UnusualDocumentReadTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void MissingTiffStripIsWhiteWithWarningAndSurvivingPixelsRemain(int photometric)
    {
        string path = WriteTiff(photometric); byte[] bytes = File.ReadAllBytes(path);
        SetElement(bytes, 273, 1, 0); SetElement(bytes, 279, 1, 0); File.WriteAllBytes(path, bytes);
        byte[] hash = SHA256.HashData(bytes);
        using var decoder = new PageDecoder();
        foreach (var purpose in new[] { PageRenderPurpose.Page, PageRenderPurpose.Thumbnail })
        {
            var frame = decoder.Render(new(path, 0, 16, 8, Purpose: purpose));
            Assert.True(frame.HasMissingRasterBlocks);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 16; x++)
            {
                byte expected = y is 2 or 3 ? (byte)255 : (byte)(20 + y / 2 * 50);
                Assert.Equal(new byte[] { expected, expected, expected, 255 }, frame.Pixels.AsSpan((y * 16 + x) * 4, 4).ToArray());
            }
        }
        var reduced = decoder.Render(new(path, 0, 8, 4));
        Assert.True(reduced.HasMissingRasterBlocks); Assert.Equal(255, reduced.Pixels[8 * 4]);
        Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
    }

    [Fact]
    public void EntirelyAbsentRasterStillReturnsWarningAndSourceGeometry()
    {
        string path = WriteTiff(0); byte[] bytes = File.ReadAllBytes(path);
        for (int n = 0; n < 4; n++) { SetElement(bytes, 273, n, 0); SetElement(bytes, 279, n, 0); }
        File.WriteAllBytes(path, bytes);
        using var decoder = new PageDecoder(); var frame = decoder.Render(new(path, 0, 8, 4));
        Assert.True(frame.HasMissingRasterBlocks); Assert.All(frame.Pixels, value => Assert.Equal(255, value));
        Assert.Equal(16, frame.SourceGeometry!.Width); Assert.Equal(8, frame.SourceGeometry.Height);
    }

    [Fact]
    public void CorruptNonemptyCompressedBlockIsNotSilentlyReplaced()
    {
        string path = WriteTiff(1, Compression.LZW); byte[] bytes = File.ReadAllBytes(path);
        int offset = checked((int)GetElement(bytes, 273, 1));
        bytes[offset] = bytes[offset + 1] = bytes[offset + 2] = 255;
        SetElement(bytes, 279, 1, 3); File.WriteAllBytes(path, bytes);
        using var decoder = new PageDecoder();
        Assert.Throws<InvalidDataException>(() => decoder.Render(new(path, 0, 8, 4)));
        if (TiffDiagnostics.Identity().Backend == "Native")
            Assert.Throws<InvalidDataException>(() => decoder.Render(new(path, 0, 16, 8)));
    }

    [Fact]
    public void RecoveryPreviewDoesNotAuthorizePhysicalOutputOfWhiteSubstitutions()
    {
        string path = WriteTiff(1); byte[] bytes = File.ReadAllBytes(path);
        SetElement(bytes, 273, 1, 0); SetElement(bytes, 279, 1, 0); File.WriteAllBytes(path, bytes);
        using var decoder = new PageDecoder(); Assert.True(decoder.Render(new(path, 0, 16, 8)).HasMissingRasterBlocks);
        var page = Prepare(path);
        var plan = new NativeOutputPlan([new(path, bytes.Length, 1, Convert.ToHexString(SHA256.HashData(bytes)))],
            [new(0, page, new(0, 0, 16, 8), 1)], Path.Combine(root, "output.tif"), Format: "TIF");
        var error = Record.Exception(() => TiffDocumentOutputWriter.Prepare(plan));
        Assert.True(error is InvalidDataException or UnsupportedDocumentFeaturesException, error?.ToString() ?? "Unexpected successful physical output");
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void ZeroTiffDensityAdmitsPixelsWithoutInventingPhysicalDpi()
    {
        string path = WriteTiff(1); byte[] bytes = File.ReadAllBytes(path);
        SetRationalNumerator(bytes, 282, 0); SetRationalNumerator(bytes, 283, 0); File.WriteAllBytes(path, bytes);
        var page = Prepare(path);
        Assert.Null(page.DpiX); Assert.Null(page.DpiY); Assert.Null(page.Tiff!.XResolution); Assert.Null(page.Tiff.YResolution);
        using var decoder = new PageDecoder(); var frame = decoder.Render(new(path, 0, 16, 8));
        Assert.False(frame.HasMissingRasterBlocks); Assert.Null(frame.StampView); Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task MissingBlocksWarningSurvivesActualViewerAndEditorWorkerTransport(bool editorRoute)
    {
        string path = WriteTiff(1); byte[] bytes = File.ReadAllBytes(path);
        SetElement(bytes, 273, 1, 0); SetElement(bytes, 279, 1, 0); File.WriteAllBytes(path, bytes);
        string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        if (editorRoute)
        {
            await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "owned"), worker,
                new SimulatedDocumentContent((_, _, _) => Task.FromResult(false)), NullLogger<ProcessEditingArtifactProvider>.Instance);
            using var registration = provider.RegisterImport(path);
            await using var source = await provider.OpenImportAsync(registration.Selection, deadline.Token);
            var geometry = Assert.Single(source.NativePages);
            var page = new EditingPage(Guid.NewGuid(), source.Id, 0, geometry, new(0, false, false), new(0, 0, geometry.Width, geometry.Height));
            var frame = await provider.RenderAsync(source, page, null, new(), 16, 8, deadline.Token);
            Assert.True(frame.HasMissingRasterBlocks);
        }
        else
        {
            await using var renderer = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance);
            var method = typeof(ProcessPageRenderer).GetMethod("RenderPrivateAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var request = new PageRequest(path, 0, 16, 8, ExpectedBytes: bytes.Length, ExpectedFormat: "TIF", ExpectedPages: 1);
            var first = await (Task<PageFrame>)method.Invoke(renderer, [request, deadline.Token])!;
            var second = await (Task<PageFrame>)method.Invoke(renderer, [request, deadline.Token])!;
            Assert.True(first.HasMissingRasterBlocks); Assert.True(second.HasMissingRasterBlocks);
            Assert.Equal(first.Pixels, second.Pixels);
        }
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void SingleChannelJpegWithRgbTagUsesSamePixelsAsCorrectGrayTag()
    {
        string path = WriteTiff(1, Compression.JPEG); using var decoder = new PageDecoder();
        var reference = decoder.Render(new(path, 0, 16, 8));
        byte[] bytes = File.ReadAllBytes(path); SetElement(bytes, 262, 0, 2); File.WriteAllBytes(path, bytes);
        var frame = decoder.Render(new(path, 0, 16, 8));
        Assert.False(frame.HasMissingRasterBlocks); Assert.Equal(reference.Pixels, frame.Pixels);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void JpegStripsMislabelledAsDeflateUseActualEncodedPixels()
    {
        string path = Path.Combine(root, "mislabelled.tif");
        using var bitmap = new SKBitmap(16, 8); bitmap.Erase(new SKColor(40, 120, 220));
        using var image = SKImage.FromBitmap(bitmap); using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        byte[] jpeg = encoded.ToArray();
        using (var writer = Tiff.Open(path, "wl")!)
        {
            writer.SetField(TiffTag.IMAGEWIDTH, 16); writer.SetField(TiffTag.IMAGELENGTH, 8);
            writer.SetField(TiffTag.SAMPLESPERPIXEL, 3); writer.SetField(TiffTag.BITSPERSAMPLE, 8);
            writer.SetField(TiffTag.PHOTOMETRIC, Photometric.YCBCR); writer.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            writer.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE); writer.SetField(TiffTag.ROWSPERSTRIP, 8);
            Assert.Equal(jpeg.Length, writer.WriteRawStrip(0, jpeg, jpeg.Length)); Assert.True(writer.WriteDirectory());
        }
        byte[] before = File.ReadAllBytes(path);
        using var decoder = new PageDecoder(rasterDecoder: new SkiaRasterPageDecoder());
        var frame = decoder.Render(new(path, 0, 16, 8));
        Assert.InRange(frame.Pixels[2], 35, 45); Assert.InRange(frame.Pixels[1], 115, 125); Assert.InRange(frame.Pixels[0], 215, 225);
        Assert.False(frame.HasMissingRasterBlocks); Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void OmittedYcbcrSamplingIsRestoredOnlyFromMatchingVerifiedBlockLengths()
    {
        string path = Path.Combine(root, "sampling.tif"); const int width = 33, height = 16;
        byte[] samples = new byte[9 * 8 * 10];
        for (int block = 0; block < samples.Length / 10; block++)
        {
            for (int y = 0; y < 8; y++) samples[block * 10 + y] = (byte)(40 + block % 9 * 8 + y);
            samples[block * 10 + 8] = 90; samples[block * 10 + 9] = 150;
        }
        using (var writer = Tiff.Open(path, "wl")!)
        {
            writer.SetField(TiffTag.IMAGEWIDTH, width); writer.SetField(TiffTag.IMAGELENGTH, height);
            writer.SetField(TiffTag.SAMPLESPERPIXEL, 3); writer.SetField(TiffTag.BITSPERSAMPLE, 8);
            writer.SetField(TiffTag.PHOTOMETRIC, Photometric.YCBCR); writer.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            writer.SetField(TiffTag.YCBCRSUBSAMPLING, 4, 2); writer.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
            writer.SetField(TiffTag.ROWSPERSTRIP, height);
            Assert.Equal(samples.Length, writer.WriteEncodedStrip(0, samples, samples.Length)); Assert.True(writer.WriteDirectory());
        }
        using var decoder = new PageDecoder(); var reference = decoder.Render(new(path, 0, width, height));
        byte[] bytes = File.ReadAllBytes(path);
        int entry = Element(bytes, 530, 0, out _) - 8; // two SHORT values are inline.
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(entry), 65000); File.WriteAllBytes(path, bytes);
        var actual = decoder.Render(new(path, 0, width, height));
        Assert.Equal(reference.Pixels, actual.Pixels); Assert.False(actual.HasMissingRasterBlocks);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ChecksumValidShortRgbStripRetainsWholeRowsAndWarns(bool corruptChecksum)
    {
        if (TiffDiagnostics.Identity().Backend != "Native") return; // Native exposes strict RGBA errors; its fallback owns this recovery.
        string path = WriteTiff(2, Compression.ADOBE_DEFLATE); byte[] bytes = File.ReadAllBytes(path);
        using var encoded = new MemoryStream();
        using (var zip = new ZLibStream(encoded, CompressionLevel.Fastest, leaveOpen: true)) zip.Write(Enumerable.Repeat((byte)80, 16 * 3).ToArray());
        byte[] strip = encoded.ToArray(); if (corruptChecksum) strip[^1] ^= 1;
        SetElement(bytes, 273, 1, checked((uint)bytes.Length)); SetElement(bytes, 279, 1, checked((uint)strip.Length));
        byte[] source = bytes.Concat(strip).ToArray(); File.WriteAllBytes(path, source);
        using var decoder = new PageDecoder();
        if (corruptChecksum) { Assert.Throws<InvalidDataException>(() => decoder.Render(new(path, 0, 16, 8))); return; }
        var frame = decoder.Render(new(path, 0, 16, 8));
        Assert.True(frame.HasMissingRasterBlocks);
        Assert.Equal(new byte[] { 80, 80, 80, 255 }, frame.Pixels.AsSpan(2 * 16 * 4, 4).ToArray());
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, frame.Pixels.AsSpan(3 * 16 * 4, 4).ToArray());
        var thumbnail = decoder.Render(new(path, 0, 8, 4, Purpose: PageRenderPurpose.Thumbnail));
        Assert.True(thumbnail.HasMissingRasterBlocks);
        Assert.Equal(source, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void AcroFormWidgetAppearanceIsVisibleOnlyInLayeredPreview(bool signature)
    {
        string path = Path.Combine(root, "form.pdf"); WriteWidgetPdf(path, signature);
        byte[] before = File.ReadAllBytes(path); using var decoder = new PageDecoder();
        var request = new PageRequest(path, 0, 100, 100, ExpectedBytes: before.Length, ExpectedFormat: "PDF", ExpectedPages: 1);
        var full = decoder.Render(request);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, full.Pixels.AsSpan((50 * 100 + 50) * 4, 4).ToArray());
        var thumbnail = decoder.Render(request with { Purpose = PageRenderPurpose.Thumbnail });
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, thumbnail.Pixels.AsSpan((50 * 100 + 50) * 4, 4).ToArray());
        var hidden = decoder.Render(request, new(request, false, [], [], "Hidden", null, []));
        Assert.Equal(thumbnail.Pixels, hidden.Pixels);
        var rotated = decoder.Render(request with { QuarterTurns = 1, Region = new(20, 20, 60, 60) });
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, rotated.Pixels.AsSpan((50 * 100 + 50) * 4, 4).ToArray());
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    private NativeEditingPage Prepare(string path)
    {
        using var preparation = new SourcePreparationDecoder(); NativeEditingPage? page = null;
        preparation.Prepare(new(path, Path.Combine(root, Guid.NewGuid().ToString("N") + ".tif")),
            reply => { if (reply.Kind == "Pages") page = Assert.Single(reply.Pages); });
        return Assert.IsType<NativeEditingPage>(page);
    }

    private string WriteTiff(int photometric, Compression compression = Compression.NONE)
    {
        string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tif");
        using var writer = Tiff.Open(path, "wl")!; int channels = photometric == 2 ? 3 : 1;
        writer.SetField(TiffTag.IMAGEWIDTH, 16); writer.SetField(TiffTag.IMAGELENGTH, 8);
        writer.SetField(TiffTag.SAMPLESPERPIXEL, channels); writer.SetField(TiffTag.BITSPERSAMPLE, 8);
        writer.SetField(TiffTag.PHOTOMETRIC, photometric); writer.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        writer.SetField(TiffTag.COMPRESSION, compression); writer.SetField(TiffTag.ROWSPERSTRIP, compression == Compression.JPEG ? 8 : 2);
        writer.SetField(TiffTag.XRESOLUTION, 200.0); writer.SetField(TiffTag.YRESOLUTION, 200.0);
        writer.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
        for (int y = 0; y < 8; y++)
        {
            int value = 20 + y / 2 * 50;
            Assert.True(writer.WriteScanline(Enumerable.Repeat((byte)(photometric == 0 ? 255 - value : value), 16 * channels).ToArray(), y));
        }
        Assert.True(writer.WriteDirectory()); return path;
    }

    private static int Element(byte[] bytes, int tag, int element, out bool word)
    {
        int directory = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        int entries = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(directory));
        for (int n = 0; n < entries; n++)
        {
            int entry = directory + 2 + n * 12;
            if (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(entry)) != tag) continue;
            word = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(entry + 2)) == 3;
            int count = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 4))), size = word ? 2 : 4;
            Assert.InRange(element, 0, count - 1);
            int location = count * size <= 4 ? entry + 8 : checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 8)));
            return location + element * size;
        }
        throw new InvalidDataException("Synthetic tag missing");
    }
    private static uint GetElement(byte[] bytes, int tag, int element)
    { int offset = Element(bytes, tag, element, out bool word); return word ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset)) : BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)); }
    private static void SetElement(byte[] bytes, int tag, int element, uint value)
    {
        int offset = Element(bytes, tag, element, out bool word);
        if (word) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), checked((ushort)value));
        else BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
    }
    private static void SetRationalNumerator(byte[] bytes, int tag, uint value)
    {
        // Rational entries always point at an 8-byte numerator/denominator pair.
        int offset = checked((int)GetElement(bytes, tag, 0));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
    }
    private static void WriteWidgetPdf(string path, bool signature)
    {
        string red = "1 0 0 rg 0 0 60 60 re f\n";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Annots [6 0 R] >>",
            "<< >>", "<< /Fields [6 0 R] /NeedAppearances false >>",
            $"<< /Type /Annot /Subtype /Widget /FT /{(signature ? "Sig" : "Tx")} /T (Synthetic) /Rect [20 20 80 80] /P 3 0 R /F 4 /AP << /N 7 0 R >> >>",
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 60 60] /Resources << >> /Length {red.Length} >>\nstream\n{red}endstream"];
        using var output = File.Create(path); void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));
        Write("%PDF-1.4\n"); var offsets = new List<long>();
        for (int n = 0; n < objects.Length; n++) { offsets.Add(output.Position); Write($"{n + 1} 0 obj\n{objects[n]}\nendobj\n"); }
        long xref = output.Position; Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
}
