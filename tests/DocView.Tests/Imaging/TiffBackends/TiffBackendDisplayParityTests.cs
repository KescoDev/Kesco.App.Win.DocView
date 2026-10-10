using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed class TiffBackendDisplayParityTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Tiff-Display-" + Guid.NewGuid().ToString("N"));
    public TiffBackendDisplayParityTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    // Lossless codecs require exact display pixels. JPEG comparison is against decoding
    // the same compressed bytes with the independent oracle, with a predeclared 3/255
    // per-channel tolerance for different IDCT rounding implementations.
    [Theory]
    [InlineData("palette", false)] [InlineData("alpha", false)]
    [InlineData("planar", false)] [InlineData("packbits", true)]
    [InlineData("g3", false)] [InlineData("g4", true)]
    [InlineData("jpeg", false)] [InlineData("deflate", true)]
    public void SelectedDecoderMatchesIndependentDisplayOracle(string kind, bool bigEndian)
    {
        string path = Path.Combine(root, "цвет Ω.tif");
        const int width = 32, height = 24;
        bool bilevel = kind is "g3" or "g4", palette = kind == "palette", alpha = kind == "alpha", planar = kind == "planar";
        int samples = bilevel || palette ? 1 : alpha ? 4 : 3;
        using (var writer = Tiff.Open(path, bigEndian ? "wb" : "wl")!)
        {
            writer.SetField(TiffTag.IMAGEWIDTH, width); writer.SetField(TiffTag.IMAGELENGTH, height);
            writer.SetField(TiffTag.BITSPERSAMPLE, bilevel ? 1 : 8); writer.SetField(TiffTag.SAMPLESPERPIXEL, samples);
            writer.SetField(TiffTag.PHOTOMETRIC, bilevel ? Photometric.MINISBLACK : palette ? Photometric.PALETTE : Photometric.RGB);
            writer.SetField(TiffTag.PLANARCONFIG, planar ? PlanarConfig.SEPARATE : PlanarConfig.CONTIG);
            writer.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); writer.SetField(TiffTag.ROWSPERSTRIP, 8);
            writer.SetField(TiffTag.COMPRESSION, kind switch { "g3" => Compression.CCITTFAX3, "g4" => Compression.CCITTFAX4, "jpeg" => Compression.JPEG, "packbits" => Compression.PACKBITS, "deflate" => Compression.ADOBE_DEFLATE, _ => Compression.LZW });
            if (alpha) writer.SetField(TiffTag.EXTRASAMPLES, 1, new[] { ExtraSample.UNASSALPHA });
            if (palette)
            {
                ushort[] red = new ushort[256], green = new ushort[256], blue = new ushort[256];
                for (int i = 0; i < 256; i++) { red[i] = (ushort)(i * 257); green[i] = (ushort)((255 - i) * 257); blue[i] = (ushort)((i / 2) * 257); }
                writer.SetField(TiffTag.COLORMAP, red, green, blue);
            }
            for (short plane = 0; plane < (planar ? samples : 1); plane++) for (int y = 0; y < height; y++)
            {
                byte[] row = new byte[bilevel ? width / 8 : width * (planar ? 1 : samples)];
                for (int x = 0; x < width; x++)
                {
                    if (bilevel) { if ((x / 4 + y / 4) % 2 == 0) row[x / 8] |= (byte)(128 >> (x % 8)); }
                    else if (palette) row[x] = (byte)(x * 7 + y * 3);
                    else if (planar) row[x] = (byte)(30 + plane * 50 + x * 2 + y);
                    else { row[x * samples] = (byte)(30 + x * 3); row[x * samples + 1] = (byte)(40 + y * 4); row[x * samples + 2] = 100; if (alpha) row[x * samples + 3] = (byte)(50 + x * 5); }
                }
                Assert.True(writer.WriteScanline(row, y, plane));
            }
            Assert.True(writer.WriteDirectory());
        }
        byte[] sourceHash = SHA256.HashData(File.ReadAllBytes(path));
        int[] reference = new int[width * height];
        using (var oracle = Tiff.Open(path, "r")!) Assert.True(oracle.ReadRGBAImageOriented(width, height, reference, Orientation.TOPLEFT));
        using var decoder = new PageDecoder();
        var frame = decoder.Render(new(path, 0, width, height));
        Assert.Equal(width, frame.Width); Assert.Equal(height, frame.Height);
        for (int i = 0; i < reference.Length; i++)
        {
            int white = 255 - (int)((uint)reference[i] >> 24);
            for (int c = 0; c < 3; c++)
            {
                int expected = Math.Min(255, ((reference[i] >> ((2 - c) * 8)) & 255) + white);
                Assert.InRange(Math.Abs(frame.Pixels[i * 4 + c] - expected), 0, kind == "jpeg" ? 3 : 0);
            }
            Assert.Equal(255, frame.Pixels[i * 4 + 3]);
        }
        Assert.Equal(sourceHash, SHA256.HashData(File.ReadAllBytes(path)));
    }
}
