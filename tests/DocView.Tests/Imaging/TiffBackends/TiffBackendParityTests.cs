using System.Buffers.Binary;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed class TiffBackendParityTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Tiff-Parity-" + Guid.NewGuid().ToString("N"));
    public TiffBackendParityTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData(1, false)] [InlineData(2, false)] [InlineData(4, false)] [InlineData(8, false)] [InlineData(16, false)]
    [InlineData(1, true)] [InlineData(2, true)] [InlineData(4, true)] [InlineData(8, true)] [InlineData(16, true)]
    public void LosslessCropRotateRetainsUnsignedPrecisionEndianAndDpi(int bits, bool bigEndian)
    {
        string source = Path.Combine(root, "Исходник Ω.tif"), prepared = Path.Combine(root, "prepared.tif"), output = Path.Combine(root, "output.tif");
        WriteSamples(source, bits, bigEndian);
        byte[] original = SHA256.HashData(File.ReadAllBytes(source));
        var replies = new List<SourcePreparationReply>();
        using (var inspection = new SourcePreparationDecoder()) inspection.Prepare(new(source, prepared), replies.Add);
        var page = Assert.Single(replies.Where(reply => reply.Kind == "Pages").SelectMany(reply => reply.Pages));
        var ready = Assert.Single(replies.Where(reply => reply.Kind == "Ready"));
        var plan = new NativeOutputPlan([new(prepared, ready.Bytes, 1, ready.Sha256!)],
            [new(0, page, new(8, 4, 16, 16), 1)], output, 1024 * 1024, "TIF");
        using var measurement = TiffDiagnostics.BeginRequest();
        var receipt = TiffDocumentOutputWriter.Prepare(plan);
        Assert.False(receipt.OriginalPassthrough);
        Assert.Equal(original, SHA256.HashData(File.ReadAllBytes(source)));
        Assert.Equal(original, SHA256.HashData(File.ReadAllBytes(prepared)));
        using var oracle = Tiff.Open(output, "r")!;
        Assert.NotNull(oracle); Assert.Equal(bits, oracle.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt());
        Assert.Equal(16, oracle.GetField(TiffTag.IMAGEWIDTH)[0].ToInt());
        Assert.Equal(300, oracle.GetField(TiffTag.XRESOLUTION)[0].ToDouble());
        Assert.Equal(150, oracle.GetField(TiffTag.YRESOLUTION)[0].ToDouble());
        Assert.Equal((int)Compression.ADOBE_DEFLATE, oracle.GetField(TiffTag.COMPRESSION)[0].ToInt());
        var tile = new byte[256 * 256 * bits / 8];
        Assert.Equal(tile.Length, oracle.ReadEncodedTile(0, tile, 0, tile.Length));
        for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
            Assert.Equal(Value(8 + y, 4 + 15 - x, bits), Sample(tile, y * 256 + x, bits));
        Assert.Contains(measurement.Snapshot().Stages, stage => stage.Stage == "Encode" && stage.DurationTicks > 0);
    }

    [Fact]
    public void UnchangedWholeSourceRemainsByteExact()
    {
        string source = Path.Combine(root, "source.tif"), prepared = Path.Combine(root, "prepared.tif"), output = Path.Combine(root, "output.tif");
        WriteSamples(source, 16, true);
        var replies = new List<SourcePreparationReply>();
        using (var decoder = new SourcePreparationDecoder()) decoder.Prepare(new(source, prepared), replies.Add);
        var page = Assert.Single(replies.SelectMany(reply => reply.Pages));
        var ready = replies.Single(reply => reply.Kind == "Ready");
        var plan = new NativeOutputPlan([new(prepared, ready.Bytes, 1, ready.Sha256!)],
            [new(0, page, new(0, 0, page.Width, page.Height), 0)], output, 1024 * 1024, "TIF");
        Assert.True(TiffDocumentOutputWriter.Prepare(plan).OriginalPassthrough);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData(3, false)] [InlineData(3, true)] [InlineData(4, false)] [InlineData(4, true)]
    public void PhysicalRgbAndAlphaWritesRetainAllSixteenBitChannels(int channels, bool bigEndian)
    {
        string source = Path.Combine(root, "source.tif"), prepared = Path.Combine(root, "prepared.tif"), result = Path.Combine(root, "result.tif");
        WriteSamples(source, 16, bigEndian, channels);
        var replies = new List<SourcePreparationReply>();
        using (var decoder = new SourcePreparationDecoder()) decoder.Prepare(new(source, prepared), replies.Add);
        var page = Assert.Single(replies.SelectMany(reply => reply.Pages)); var ready = replies.Single(reply => reply.Kind == "Ready");
        var plan = new NativeOutputPlan([new(prepared, ready.Bytes, 1, ready.Sha256!)],
            [new(0, page, new(8, 4, 16, 16), 1)], result, 1024 * 1024, "TIF");
        Assert.False(TiffDocumentOutputWriter.Prepare(plan).OriginalPassthrough);
        using var oracle = Tiff.Open(result, "r")!;
        Assert.Equal(16, oracle.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt());
        Assert.Equal(channels, oracle.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt());
        if (channels == 4) Assert.Equal((int)ExtraSample.UNASSALPHA, oracle.GetField(TiffTag.EXTRASAMPLES)[1].ToShortArray()[0]);
        byte[] tile = new byte[256 * 256 * channels * 2];
        Assert.Equal(tile.Length, oracle.ReadEncodedTile(0, tile, 0, tile.Length));
        for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) for (int c = 0; c < channels; c++)
            Assert.Equal((Value(8 + y, 4 + 15 - x, 16) + c * 1000) & 65535,
                BinaryPrimitives.ReadUInt16LittleEndian(tile.AsSpan(((y * 256 + x) * channels + c) * 2)));
    }

    private static int Value(int x, int y, int bits) => (x * 37 + y * 113) & ((1 << bits) - 1);
    private static int Sample(byte[] bytes, int sample, int bits) => bits switch
    {
        16 => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(sample * 2)),
        8 => bytes[sample],
        _ => (bytes[sample * bits / 8] >> (8 - bits - sample * bits % 8)) & ((1 << bits) - 1)
    };
    private static void WriteSamples(string path, int bits, bool bigEndian, int channels = 1)
    {
        using var file = Tiff.Open(path, bigEndian ? "wb" : "wl")!;
        file.SetField(TiffTag.IMAGEWIDTH, 32); file.SetField(TiffTag.IMAGELENGTH, 24);
        file.SetField(TiffTag.BITSPERSAMPLE, bits); file.SetField(TiffTag.SAMPLESPERPIXEL, channels);
        file.SetField(TiffTag.PHOTOMETRIC, channels == 1 ? Photometric.MINISBLACK : Photometric.RGB); file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        if (channels == 4) file.SetField(TiffTag.EXTRASAMPLES, 1, new[] { ExtraSample.UNASSALPHA });
        file.SetField(TiffTag.SAMPLEFORMAT, SampleFormat.UINT); file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
        file.SetField(TiffTag.COMPRESSION, Compression.LZW); file.SetField(TiffTag.ROWSPERSTRIP, 8);
        file.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH); file.SetField(TiffTag.XRESOLUTION, 150f); file.SetField(TiffTag.YRESOLUTION, 300f);
        for (int y = 0; y < 24; y++)
        {
            byte[] row = new byte[32 * bits / 8 * channels];
            for (int x = 0; x < 32; x++)
            {
                int value = Value(x, y, bits);
                if (bits == 16) for (int c = 0; c < channels; c++) BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan((x * channels + c) * 2), (ushort)((value + c * 1000) & 65535));
                else if (bits == 8) row[x] = (byte)value;
                else row[x * bits / 8] |= (byte)(value << (8 - bits - x * bits % 8));
            }
            Assert.True(file.WriteScanline(row, y));
        }
        Assert.True(file.WriteDirectory());
    }
}
