using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;

namespace DocView.Tests;

/// <summary>Exercises real worker output with independently assembled legacy Wang/DIB records and WIC pixel readback.</summary>
public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task EmbeddedImageKeepRetainsEveryRecordAndOriginalSourceBytes()
    {
        string path = Path.Combine(directory, "embedded-keep.tif");
        byte[] tag = WriteEmbeddedImageFixture(path), hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var inspected = await provider.ReadAnnotationsAsync(source, page, default);
        var image = Assert.Single(inspected.Marks); Assert.Equal(EditingAnnotationKind.Image, image.Kind);
        Assert.False(image.CanEdit); Assert.Equal(new EditingRectangle(16, 20, 24, 32), image.Bounds);
        var existing = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        Assert.Equal(tag, ReadWangTag(PreparedPath(output, existing)));
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Theory]
    [InlineData(0, false, 8, 8, 32, 40, 1)]
    [InlineData(1, false, 24, 8, 56, 32, 2)]
    [InlineData(2, false, 16, 24, 40, 56, 3)]
    [InlineData(3, false, 8, 16, 40, 40, 4)]
    [InlineData(0, true, 16, 8, 40, 40, 5)]
    [InlineData(1, true, 24, 16, 56, 40, 8)]
    [InlineData(2, true, 8, 24, 32, 56, 7)]
    [InlineData(3, true, 8, 8, 40, 32, 6)]
    public async Task EmbeddedImagePhysicalTransformChangesOnlyBoundsAndRotation(int turns, bool mirror,
        int left, int top, int right, int bottom, int markRotation)
    {
        string path = Path.Combine(directory, "embedded-transform.tif");
        byte[] tag = WriteEmbeddedImageFixture(path), hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.Crop(page.Id, new(8, 12, 48, 64));
        if (mirror) state.FlipHorizontal([page.Id]);
        if (turns != 0) state.Rotate([page.Id], turns);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        // Expected edge coordinates/D4 codes are literal source-space references, not obtained from the production transformer.
        byte[] expected = (byte[])tag.Clone();
        int[] edges = [left, top, right, bottom];
        for (int i = 0; i < edges.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(expected.AsSpan(20 + i * 4), edges[i]);
        BinaryPrimitives.WriteInt32LittleEndian(expected.AsSpan(200), markRotation);
        Assert.Equal(expected, ReadWangTag(PreparedPath(output)));
        var frame = Assert.Single(await ReadWic(PreparedPath(output)));
        Assert.Equal(turns % 2 == 0 ? 48 : 64, frame.Width); Assert.Equal(turns % 2 == 0 ? 64 : 48, frame.Height);
        Assert.Equal(300, frame.DpiX, 4); Assert.Equal(300, frame.DpiY, 4);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task EmbeddedImageBurnWritesColoredPixelsAndPreservesTheBottomLeftTransparencyKey()
    {
        string path = Path.Combine(directory, "embedded-burn.tif"); WriteEmbeddedImageFixture(path);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var before = Assert.Single(await ReadWic(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        // Hiding a view is not output removal: the explicit Burn workflow uses the complete retained layer set.
        var hidden = await provider.RenderAsync(source, page, null, new(EditingAnnotationViewMode.Hidden), 64, 96, default);
        Assert.Equal(Convert.FromBase64String(before.Pixels), hidden.Pixels);
        state.ApplyOutputOptions([page.Id], new(Annotations: EditingAnnotationOutput.Burn));
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        string prepared = PreparedPath(output); var after = Assert.Single(await ReadWic(prepared));
        byte[] pixels = Convert.FromBase64String(after.Pixels), original = Convert.FromBase64String(before.Pixels);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(pixels, 20, 24));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(pixels, 36, 24));
        Assert.Equal(Pixel(original, 20, 48), Pixel(pixels, 20, 48));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(pixels, 36, 48));
        Assert.Equal(Pixel(original, 2, 2), Pixel(pixels, 2, 2));
        using var tiff = Tiff.Open(prepared, "r"); Assert.Null(tiff.GetField((TiffTag)32932));
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));

        static byte[] Pixel(byte[] bytes, int x, int y) => bytes.AsSpan((y * 64 + x) * 4, 4).ToArray();
    }

    [Theory]
    [InlineData(4, 1, false)] // Unsupported compressed embedded DIB must not disappear from successful output.
    [InlineData(int.MaxValue, 0, false)] // Oversized declared dimensions must fail before allocating their raster.
    [InlineData(4, 0, true)] // A valid header with truncated rows is not an empty annotation.
    public async Task UnsupportedEmbeddedImageRemainsExactInKeepButRefusesPreviewAndBurn(int width, int compression, bool truncated)
    {
        string path = Path.Combine(directory, "embedded-unsupported.tif");
        byte[] tag = WriteEmbeddedImageFixture(path, width, compression, truncated), hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var existing = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        Assert.Equal(tag, ReadWangTag(PreparedPath(output, existing)));
        int files = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length;
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.RenderAsync(source, page, null, new(), 64, 96, default));
        state.ApplyOutputOptions([page.Id], new(Annotations: EditingAnnotationOutput.Burn));
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default));
        Assert.True(state.IsDirty); Assert.Equal(files, Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task EmbeddedImageCannotBecomeASuccessfulPdfKeepByDroppingItsOriginalResource()
    {
        string path = Path.Combine(directory, "embedded-to-pdf.tif"); WriteEmbeddedImageFixture(path);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        int files = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length;
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default));
        Assert.Equal(files, Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    /// <summary>Independent little-endian source fixture following TiffAnnotationsExtensions.GetAnnotationTiffBytes and AN_NEW_ROTATE_STRUCT.</summary>
    /// <remarks>No production Wang writer generates the expected data. The 4x4 bottom-up BI_RGB image has
    /// red/green/white/blue quadrants; white at bottom-left is the audited MakeTransparent key. Reserved
    /// sentinels, group/index and the complete rotation tail prove untouched records are preserved.</remarks>
    private static byte[] WriteEmbeddedImageFixture(string path, int width = 4, int compression = 0, bool truncated = false)
    {
        FixtureCorpus.WriteTiff(path, 64, 96, 1);
        using var data = new MemoryStream(); using var writer = new BinaryWriter(data, Encoding.ASCII, leaveOpen: true);
        writer.Write(196612); writer.Write(1); writer.Write(5); writer.Write(164);
        byte[] attributes = new byte[164];
        int[] fields = [1, 16, 20, 40, 52];
        for (int i = 0; i < fields.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(i * 4), fields[i]);
        BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(112), 1700000000);
        BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(116), 1);
        BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(124), 0x12345678);
        writer.Write(attributes);
        using var rotation = new MemoryStream(); using (var fieldsWriter = new BinaryWriter(rotation, Encoding.ASCII, leaveOpen: true))
            foreach (int value in new[] { 1, 1000, 96, 96, 96, 96, 0, 0, 0x23456789 }) fieldsWriter.Write(value);
        Named("OiAnoDat", rotation.ToArray());
        using var bitmap = new MemoryStream(); using (var pixels = new BinaryWriter(bitmap, Encoding.ASCII, leaveOpen: true))
        {
            pixels.Write(40); pixels.Write(width); pixels.Write(4); pixels.Write((ushort)1); pixels.Write((ushort)24);
            pixels.Write(compression); pixels.Write(48); pixels.Write(3780); pixels.Write(3780); pixels.Write(0); pixels.Write(0);
            for (int y = 3; y >= 0; y--) for (int x = 0; x < 4; x++)
                pixels.Write((x < 2, y < 2) switch
                { (true, true) => new byte[] { 0, 0, 255 }, (false, true) => [0, 255, 0], (true, false) => [255, 255, 255], _ => [255, 0, 0] });
        }
        byte[] dib = bitmap.ToArray(); Named("OiDIB", truncated ? dib[..^1] : dib);
        Named("OiGroup", Encoding.ASCII.GetBytes("synthetic-embedded\0")); Named("OiIndex", Encoding.ASCII.GetBytes("1\0"));
        byte[] tag = data.ToArray();
        using var tiff = Tiff.Open(path, "r+");
        tiff.MergeFieldInfo([new TiffFieldInfo((TiffTag)32932, -3, -3, TiffType.BYTE, FieldBit.Custom, true, true, "OIAN_MARK_ATTRIBUTES")], 1);
        Assert.True(tiff.SetField((TiffTag)32932, tag.Length, tag)); Assert.True(tiff.RewriteDirectory());
        return tag;

        void Named(string name, byte[] payload)
        {
            writer.Write(6); writer.Write(12);
            byte[] label = new byte[8]; Encoding.ASCII.GetBytes(name).CopyTo(label, 0);
            writer.Write(label); writer.Write(payload.Length); writer.Write(payload);
        }
    }

    private static byte[] ReadWangTag(string path)
    {
        using var tiff = Tiff.Open(path, "r"); Assert.NotNull(tiff);
        var fields = tiff.GetField((TiffTag)32932); Assert.NotNull(fields);
        byte[] result = fields[1].ToByteArray(); Assert.Equal(result.Length, fields[0].ToInt()); return result;
    }
}
