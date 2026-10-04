using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using UglyToad.PdfPig;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(EditingOutputFormat.Tiff)]
    [InlineData(EditingOutputFormat.Pdf)]
    public async Task MixedBmpTiffAndVectorPdfProduceOrderedNativeOutput(EditingOutputFormat format)
    {
        string bmp = Path.Combine(directory, "client.bmp"), tif = Path.Combine(directory, "archive.tif"), pdf = Path.Combine(directory, "archive.pdf");
        WriteClientBmp(bmp); FixtureCorpus.WriteTiff(tif, 64, 96, 1); FixtureCorpus.WritePdf(pdf);
        string[] paths = [bmp, tif, pdf]; var hashes = paths.Select(path => SHA256.HashData(File.ReadAllBytes(path))).ToArray();
        await using var provider = Provider(); var sources = new List<IEditingArtifactLease>();
        try
        {
            foreach (string path in paths)
            {
                using var registration = provider.RegisterImport(path);
                sources.Add(await provider.OpenImportAsync(registration.Selection, default));
            }
            var state = new DocumentEditingState([Page(sources[0])], format);
            state.Insert([Page(sources[1]), Page(sources[2])]);
            state.Crop(state.Snapshot().Pages[2].Id, new(0, 0, 60, 90));
            await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [.. sources], default);
            Assert.Equal(3, output.NativePages.Length); Assert.True(state.IsDirty);
            string prepared = PreparedPath(output);
            if (format == EditingOutputFormat.Pdf)
            {
                using var actual = PdfDocument.Open(prepared); using var original = PdfDocument.Open(pdf);
                Assert.Equal(3, actual.NumberOfPages);
                Assert.Single(actual.GetPage(1).GetImages()); Assert.Single(actual.GetPage(2).GetImages());
                Assert.Empty(actual.GetPage(3).GetImages()); Assert.Equal(original.GetPage(1).Text, actual.GetPage(3).Text);
                Assert.Equal(60, actual.GetPage(3).Width, 3); Assert.Equal(90, actual.GetPage(3).Height, 3);
            }
            else
            {
                var independent = await ReadWic(prepared);
                Assert.Equal(3, independent.Length); Assert.Equal(32, independent[0].Width); Assert.Equal(48, independent[0].Height);
                Assert.Equal(64, independent[1].Width); Assert.Equal(96, independent[1].Height);
            }
            for (int i = 0; i < paths.Length; i++) Assert.Equal(hashes[i], SHA256.HashData(await File.ReadAllBytesAsync(paths[i])));
        }
        finally { foreach (var source in sources) await source.DisposeAsync(); }
    }

    [Theory]
    [InlineData(EditingColorMode.Grayscale, 8)]
    [InlineData(EditingColorMode.BlackWhite, 1)]
    public async Task ExplicitTiffColorConversionKeepsPageGeometryAndWritesRequestedSampleDepth(EditingColorMode color, int depth)
    {
        string path = Path.Combine(directory, "color.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.ApplyOutputOptions([page.Id], new(Color: color));
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        using var actual = Tiff.Open(PreparedPath(output), "r"); Assert.NotNull(actual);
        Assert.Equal(depth, actual.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt());
        Assert.Equal(1, actual.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt());
        Assert.Equal(64, actual.GetField(TiffTag.IMAGEWIDTH)[0].ToInt()); Assert.Equal(96, actual.GetField(TiffTag.IMAGELENGTH)[0].ToInt());
        Assert.Equal(300, actual.GetField(TiffTag.XRESOLUTION)[0].ToFloat());
    }

    /// <summary>Synthetic 24-bit uncompressed client BMP with explicit 300 DPI; no platform graphics encoder.</summary>
    private static void WriteClientBmp(string path)
    {
        const int width = 32, height = 48, bytes = width * height * 3;
        using var file = File.Create(path); using var writer = new BinaryWriter(file);
        writer.Write((ushort)0x4d42); writer.Write(54 + bytes); writer.Write(0); writer.Write(54);
        writer.Write(40); writer.Write(width); writer.Write(height); writer.Write((ushort)1); writer.Write((ushort)24);
        writer.Write(0); writer.Write(bytes); writer.Write(11811); writer.Write(11811); writer.Write(0); writer.Write(0);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        { writer.Write((byte)(x * 7)); writer.Write((byte)(y * 5)); writer.Write((byte)90); }
    }
}
