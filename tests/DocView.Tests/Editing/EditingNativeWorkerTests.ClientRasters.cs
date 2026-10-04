using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using DocView.Domain;
using SkiaSharp;
using UglyToad.PdfPig;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(false, EditingOutputFormat.Tiff)]
    [InlineData(true, EditingOutputFormat.Tiff)]
    [InlineData(false, EditingOutputFormat.Pdf)]
    [InlineData(true, EditingOutputFormat.Pdf)]
    public async Task ClientPngAndJpegWithExplicitDensityConvertOnlyToTiffOrPdf(bool jpeg, EditingOutputFormat format)
    {
        string path = Path.Combine(directory, jpeg ? "client.jpg" : "client.png"); WriteClientRaster(path, jpeg);
        var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var registration = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(registration.Selection, default);
        var original = Assert.Single(source.NativePages); Assert.Equal(32, original.Width); Assert.Equal(48, original.Height);
        Assert.InRange(original.DpiX!.Value, 299, 301); Assert.InRange(original.DpiY!.Value, 299, 301);
        var page = Page(source); var state = new DocumentEditingState([page], format); state.Rotate([page.Id], 1);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        Assert.Single(output.NativePages); Assert.Equal(format, output.PreferredOutput);
        string prepared = PreparedPath(output);
        if (format == EditingOutputFormat.Tiff)
        {
            var frame = Assert.Single(await ReadWic(prepared)); Assert.Equal(48, frame.Width); Assert.Equal(32, frame.Height);
            Assert.InRange(frame.DpiX, 299, 301); Assert.InRange(frame.DpiY, 299, 301);
        }
        else
        {
            using var pdf = PdfDocument.Open(prepared); var first = pdf.GetPage(1); Assert.Single(first.GetImages());
            Assert.Equal(48 / original.DpiY.Value * 72, first.Width, 3);
            Assert.Equal(32 / original.DpiX.Value * 72, first.Height, 3);
        }
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    /// <summary>Creates only synthetic opaque pixels; inserts standard physical density instead of relying on encoder defaults.</summary>
    private static void WriteClientRaster(string path, bool jpeg)
    {
        if (!jpeg) { WriteOpaqueRgbPng(path); return; }
        using var bitmap = new SKBitmap(new SKImageInfo(32, 48, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap)) canvas.Clear(new SKColor(40, 90, 150));
        using var image = SKImage.FromBitmap(bitmap); using var data = image.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 100);
        byte[] bytes = data.ToArray();
        Assert.Equal(new byte[] { 255, 216, 255, 224 }, bytes[..4]); Assert.Equal("JFIF\0"u8.ToArray(), bytes[6..11]);
        bytes[13] = 1; BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14, 2), 300); BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(16, 2), 300);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Explicit RGB8/pHYs baseline without encoder-added precision/profile chunks outside native admission.</summary>
    private static void WriteOpaqueRgbPng(string path)
    {
        using var file = File.Create(path); file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] header = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header, 32); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 48);
        header[8] = 8; header[9] = 2; Chunk("IHDR"u8, header);
        byte[] density = new byte[9]; BinaryPrimitives.WriteInt32BigEndian(density, 11811); BinaryPrimitives.WriteInt32BigEndian(density.AsSpan(4), 11811);
        density[8] = 1; Chunk("pHYs"u8, density);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            for (int y = 0; y < 48; y++) { zlib.WriteByte(0); for (int x = 0; x < 32; x++) zlib.Write(new byte[] { 40, 90, 150 }); }
        Chunk("IDAT"u8, compressed.ToArray()); Chunk("IEND"u8, []);
        void Chunk(ReadOnlySpan<byte> kind, ReadOnlySpan<byte> payload)
        {
            Span<byte> number = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(number, payload.Length);
            file.Write(number); file.Write(kind); file.Write(payload);
            var crc = new Crc32(); crc.Append(kind); crc.Append(payload);
            BinaryPrimitives.WriteUInt32BigEndian(number, crc.GetCurrentHashAsUInt32()); file.Write(number);
        }
    }
}
