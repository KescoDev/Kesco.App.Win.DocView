using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;

namespace DocView.Tests;

// One class serializes PDFium initialization; production has exactly one decoder per worker.
public sealed class ImagingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-codec-" + Guid.NewGuid().ToString("N"));
    public ImagingTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [Theory]
    [InlineData(1, "0000\\00000001.pdf")]
    [InlineData(9999999, "0999\\09999999.pdf")]
    [InlineData(10000000, "1000\\10000000.pdf")]
    public void ArchiveNamingPreservesLegacyThreshold(int id, string suffix) =>
        Assert.Equal(Path.Combine(directory, suffix), ArchiveImagePath.Resolve(directory, id, "PDF"));

    [Fact]
    public void ArchivePathAndFrameLimitsRejectInvalidInput()
    {
        Assert.ThrowsAny<ArgumentException>(() => ArchiveImagePath.Resolve("relative", 1, "PDF"));
        Assert.ThrowsAny<ArgumentException>(() => ArchiveImagePath.Resolve(directory, -1, "PDF"));
        Assert.ThrowsAny<Exception>(() => ArchiveImagePath.Resolve(directory, 1, "../exe"));
        Assert.ThrowsAny<ArgumentException>(() => PageProtocol.Validate(new("x", 0, 99999, 1)));
        var fit = PageProtocol.Fit(10000, 10000, 4096, 4096);
        Assert.True((long)fit.Width * fit.Height <= PageProtocol.MaxPixels);
    }

    [Theory]
    [InlineData(1, 0, 0)] [InlineData(2, 0, 1)] [InlineData(3, 0, 3)] [InlineData(4, 0, 2)]
    [InlineData(5, 0, 0)] [InlineData(6, 0, 2)] [InlineData(7, 0, 3)] [InlineData(8, 0, 1)]
    [InlineData(1, 1, 2)] [InlineData(1, 2, 3)] [InlineData(1, 3, 1)]
    [InlineData(6, 1, 3)] [InlineData(8, 3, 3)]
    public void TiffOrientationAndViewRotationPreserveIndependentCornerReference(int orientation, int turns, int topLeft)
    {
        string path = Path.Combine(directory, "reference.tif");
        FixtureCorpus.WriteTiff(path, 64, 96, 2, orientation: orientation);
        var hash = SHA256.HashData(File.ReadAllBytes(path));
        using var decoder = new PageDecoder();
        var frame = decoder.Render(new(path, 0, 96, 96, turns));
        bool swap = (orientation >= 5) ^ (turns % 2 != 0);
        Assert.Equal(swap ? 96 : 64, frame.Width); Assert.Equal(swap ? 64 : 96, frame.Height); Assert.Equal(2, frame.PageCount);
        byte[][] bgra = [[35, 35, 220, 255], [50, 180, 35, 255], [220, 65, 40, 255], [40, 190, 230, 255]];
        Assert.Equal(bgra[topLeft], Pixel(frame, 4, 4));
        Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
    }

    [Fact]
    public void PartialTilesAndLastStripAndPageSelectionPreserveColors()
    {
        using var decoder = new PageDecoder();
        foreach (bool tiled in new[] { false, true })
        {
            string path = Path.Combine(directory, tiled + ".tif");
            FixtureCorpus.WriteTiff(path, 384, 288, 2, tiled: tiled);
            var frame = decoder.Render(new(path, 0, 384, 288));
            Assert.Equal(new byte[] { 40, 190, 230, 255 }, Pixel(frame, 380, 284));
            var second = decoder.Render(new(path, 1, 384, 288));
            Assert.Equal(new byte[] { 35, 220, 35, 255 }, Pixel(second, 4, 4));
        }
    }

    [Fact]
    public void BilevelAndPdfAreMultiPageAndMalformedInputDoesNotPoisonNextRender()
    {
        string tiff = Path.Combine(directory, "fax.tif"), pdf = Path.Combine(directory, "document.pdf"), bad = Path.Combine(directory, "bad.tif");
        FixtureCorpus.WriteTiff(tiff, 240, 320, 2, bilevel: true); FixtureCorpus.WritePdf(pdf); File.WriteAllBytes(bad, [1, 2, 3]);
        using var decoder = new PageDecoder();
        var fax = decoder.Render(new(tiff, 0, 240, 320));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(fax, 0, 0));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(fax, 150, 100));
        Assert.ThrowsAny<Exception>(() => decoder.Render(new(bad, 0, 200, 200)));
        var first = decoder.Render(new(pdf, 0, 600, 800));
        var second = decoder.Render(new(pdf, 1, 600, 800));
        Assert.Equal(3, first.PageCount); Assert.Equal(600, first.Width); Assert.Equal(800, first.Height);
        Assert.NotEqual(SHA256.HashData(first.Pixels), SHA256.HashData(second.Pixels));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(first, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => decoder.Render(new(pdf, 3, 600, 800)));
    }

    [Fact]
    public void NoisyMultipageTiffPreservesEveryPixelAtNativeSizeAndLastPageIdentity()
    {
        string path = Path.Combine(directory, "scan.tif"); StressCorpus.Write(path, 160, 240, 3);
        using var decoder = new PageDecoder();
        byte[]? first = null;
        for (int page = 0; page < 3; page++)
        {
            var frame = decoder.Render(new(path, page, 160, 240));
            using var tiff = Tiff.Open(path, "r"); Assert.True(tiff.SetDirectory((short)page));
            Assert.Equal((int)Compression.LZW, tiff.GetField(TiffTag.COMPRESSION)[0].ToInt());
            int[] raster = new int[160 * 240]; Assert.True(tiff.ReadRGBAImageOriented(160, 240, raster, Orientation.TOPLEFT));
            byte[] expected = new byte[raster.Length * 4];
            for (int i = 0; i < raster.Length; i++)
            { expected[i * 4] = (byte)(raster[i] >> 16); expected[i * 4 + 1] = (byte)(raster[i] >> 8); expected[i * 4 + 2] = (byte)raster[i]; expected[i * 4 + 3] = 255; }
            Assert.Equal(expected, frame.Pixels); Assert.Equal(3, frame.PageCount);
            if (first is null) first = SHA256.HashData(frame.Pixels); else Assert.NotEqual(first, SHA256.HashData(frame.Pixels));
        }
    }

    [Fact]
    public void NativeSizeFastPathPreservesAssociatedAlphaOnWhiteAndRejectsUseAfterDispose()
    {
        string path = Path.Combine(directory, "alpha.tif");
        using (var tiff = Tiff.Open(path, "w"))
        {
            tiff.SetField(TiffTag.IMAGEWIDTH, 2); tiff.SetField(TiffTag.IMAGELENGTH, 2);
            tiff.SetField(TiffTag.BITSPERSAMPLE, 8); tiff.SetField(TiffTag.SAMPLESPERPIXEL, 4);
            tiff.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); tiff.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            tiff.SetField(TiffTag.ROWSPERSTRIP, 2); tiff.SetField(TiffTag.EXTRASAMPLES, 1, new[] { ExtraSample.ASSOCALPHA });
            for (int y = 0; y < 2; y++) Assert.True(tiff.WriteScanline(new byte[] { 40, 20, 10, 128, 0, 0, 0, 0 }, y));
            Assert.True(tiff.WriteDirectory());
        }
        var decoder = new PageDecoder();
        try
        {
            var frame = decoder.Render(new(path, 0, 2, 2));
            Assert.Equal(new byte[] { 137, 147, 167, 255 }, Pixel(frame, 0, 0));
            Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(frame, 1, 1));
        }
        finally { decoder.Dispose(); }
        decoder.Dispose(); Assert.Throws<ObjectDisposedException>(() => decoder.Render(new(path, 0, 2, 2)));
    }

    [Fact]
    public void WangAnnotationsAreRejectedInsteadOfSilentlyDropped()
    {
        string path = Path.Combine(directory, "annotated.tif");
        FixtureCorpus.WriteTiff(path, 64, 96, 1);
        using (var tiff = Tiff.Open(path, "r+"))
        {
            tiff.MergeFieldInfo([new TiffFieldInfo((TiffTag)32932, -3, -3, TiffType.BYTE, FieldBit.Custom, true, true, "OIAN_MARK_ATTRIBUTES")], 1);
            Assert.True(tiff.SetField((TiffTag)32932, 4, new byte[] { 1, 2, 3, 4 })); Assert.True(tiff.RewriteDirectory());
        }
        using var decoder = new PageDecoder();
        Assert.Throws<UnsupportedDocumentFeaturesException>(() => decoder.Render(new(path, 0, 100, 100)));
    }

    private static byte[] Pixel(PageFrame frame, int x, int y) => frame.Pixels.AsSpan((y * frame.Width + x) * 4, 4).ToArray();
}
