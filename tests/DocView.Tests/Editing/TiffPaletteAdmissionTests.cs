using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Reflection;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests;

public sealed class TiffPaletteAdmissionTests : IDisposable
{
    private const int Width = 7, Height = 5;
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Palette-" + Guid.NewGuid().ToString("N"));
    public TiffPaletteAdmissionTests() => Directory.CreateDirectory(root);
    [Theory]
    [InlineData("missing", false)] [InlineData("missing", true)]
    [InlineData("type", false)] [InlineData("type", true)]
    [InlineData("count", false)] [InlineData("count", true)]
    [InlineData("zeroBits", false)] [InlineData("wideBits", false)]
    public void RewritingMalformedPaletteRefusesBeforeOutputCreation(string defect, bool subset)
    {
        string source = WritePalette(subset ? 2 : 1); Mutate(source, defect); string before = Hash(source);
        string output = Path.Combine(root, "refused.tif");
        var error = Assert.Throws<UnsupportedDocumentFeaturesException>(() => TiffDocumentOutputWriter.Prepare(Plan(source, output, subset ? 2 : 1, subset ? 0 : 1)));
        Assert.Equal(NativeOutputRefusal.TiffSamples, error.Reason);
        Assert.False(File.Exists(output)); Assert.Equal(before, Hash(source));
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ValidPaletteRewriteRetainsExactIndependentPhysicalPixels(bool subset)
    {
        string source = WritePalette(subset ? 2 : 1); string before = Hash(source); string output = Path.Combine(root, "valid.tif");
        var receipt = TiffDocumentOutputWriter.Prepare(Plan(source, output, subset ? 2 : 1, subset ? 0 : 1));
        Assert.Equal(1, receipt.PageCount); Assert.Equal(Hash(output), receipt.Sha256);
        var original = Decode(source); var actual = Decode(output);
        Assert.Equal(subset ? Width : Height, actual.Width); Assert.Equal(subset ? Height : Width, actual.Height);
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
            Assert.Equal(original.Pixels[y * Width + x], actual.Pixels[subset ? y * Width + x : x * Height + Height - 1 - y]);
        Assert.Equal(before, Hash(source));
    }
    [Fact]
    public void WholeValidPalettePassthroughRemainsByteExact()
    {
        string source = WritePalette(1), output = Path.Combine(root, "pass.tif"); string before = Hash(source);
        var receipt = TiffDocumentOutputWriter.Prepare(Plan(source, output, 1, 0));
        Assert.True(receipt.OriginalPassthrough); Assert.Equal(before, receipt.Sha256); Assert.Equal(before, Hash(output));
    }
    [Fact]
    public void WholeMalformedPaletteIsNotRoutedThroughTheRewriteGuard()
    {
        string source = WritePalette(1); Mutate(source, "missing"); string output = Path.Combine(root, "original.tif"); string before = Hash(source);
        // Native can preserve the original opaque file; Managed already refuses its independent reopen.
        // This test protects byte-exact passthrough from new selected-page validation, not palette validity.
        string? backend = typeof(TiffDocumentOutputWriter).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value;
        if (backend == "Native")
        { var receipt = TiffDocumentOutputWriter.Prepare(Plan(source, output, 1, 0)); Assert.True(receipt.OriginalPassthrough); }
        else
        {
            Assert.Equal("Managed", backend);
            var error = Assert.Throws<InvalidDataException>(() => TiffDocumentOutputWriter.Prepare(Plan(source, output, 1, 0)));
            Assert.Equal("Prepared TIFF cannot be opened.", error.Message);
        }
        Assert.True(File.Exists(output)); Assert.Equal(before, Hash(output)); Assert.Equal(before, Hash(source));
    }
    private static NativeOutputPlan Plan(string source, string output, int pages, int turns)
    {
        var page = new NativeEditingPage(0, Width, Height, 300, 300, Tiff: new(Width, Height, 1, 300, 300, 2));
        return new([new(source, new FileInfo(source).Length, pages, Hash(source))], [new(0, page, new(0, 0, Width, Height), turns)], output, Format: "TIF");
    }
    private string WritePalette(int pages)
    {
        string path = Path.Combine(root, "source.tif");
        using var image = Tiff.Open(path, "w")!;
        for (int page = 0; page < pages; page++)
        {
            image.SetField(TiffTag.IMAGEWIDTH, Width); image.SetField(TiffTag.IMAGELENGTH, Height);
            image.SetField(TiffTag.BITSPERSAMPLE, 8); image.SetField(TiffTag.SAMPLESPERPIXEL, 1);
            image.SetField(TiffTag.PHOTOMETRIC, Photometric.PALETTE); image.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            image.SetField(TiffTag.COMPRESSION, Compression.NONE); image.SetField(TiffTag.ROWSPERSTRIP, Height);
            image.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); image.SetField(TiffTag.XRESOLUTION, 300.0);
            image.SetField(TiffTag.YRESOLUTION, 300.0); image.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            var red = Enumerable.Range(0, 256).Select(value => (short)(value * 257)).ToArray();
            var green = Enumerable.Range(0, 256).Select(value => (short)((255 - value) * 257)).ToArray();
            var blue = Enumerable.Range(0, 256).Select(value => (short)((value ^ 0x55) * 257)).ToArray();
            image.SetField(TiffTag.COLORMAP, red, green, blue);
            for (int row = 0; row < Height; row++) Assert.True(image.WriteScanline(Enumerable.Range(0, Width).Select(x => (byte)(row * 31 + x * 7 + page)).ToArray(), row));
            Assert.True(image.WriteDirectory());
        }
        return path;
    }
    private static void Mutate(string path, string defect)
    {
        byte[] bytes = File.ReadAllBytes(path); int ifd = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ifd));
        int number = Enumerable.Range(0, count).Single(index => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ifd + 2 + index * 12)) == (defect is "zeroBits" or "wideBits" ? 258 : 320));
        int entry = ifd + 2 + number * 12;
        if (defect == "missing")
        {
            uint next = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(ifd + 2 + count * 12));
            Buffer.BlockCopy(bytes, entry + 12, bytes, entry, (count - number - 1) * 12);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ifd), (ushort)(count - 1));
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ifd + 2 + (count - 1) * 12), next);
        }
        else if (defect == "type") BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(entry + 2), 1);
        else if (defect == "count") BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry + 4), 767);
        else BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(entry + 8), defect == "zeroBits" ? (ushort)0 : (ushort)17);
        File.WriteAllBytes(path, bytes);
    }
    private static (int Width, int Height, int[] Pixels) Decode(string path)
    {
        using var image = Tiff.Open(path, "r")!; int width = image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        var pixels = new int[width * height]; Assert.True(image.ReadRGBAImageOriented(width, height, pixels, Orientation.TOPLEFT)); return (width, height, pixels);
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public void Dispose()
    {
        string target = Path.GetFullPath(root), temporary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(target).StartsWith("DocView-Palette-", StringComparison.Ordinal)) throw new InvalidOperationException("Invalid palette fixture cleanup root.");
        Directory.Delete(target, true);
    }
}
