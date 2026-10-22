using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed partial class TiffCoverageTests
{
    [Theory]
    [InlineData(1, false, false)]
    [InlineData(1, true, false)]
    [InlineData(8, false, false)]
    [InlineData(8, true, false)]
    [InlineData(1, false, true)]
    [InlineData(8, true, true)]
    public void FractionalCoverageMatchesIndependentSourceArea(int bits, bool minisWhite, bool tiled)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-Coverage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "small.tif"); const int width = 43, height = 31;
            byte Gray(int x, int y) => bits == 1 ? (byte)(x == 7 || y == 9 ? 0 : 255) : (byte)((x * 11 + y * 19) % 256);
            Write(path, width, height, bits, minisWhite, tiled, Gray);
            using var capture = TiffDiagnostics.BeginRequest(true);
            using var decoder = new PageDecoder();
            var frame = decoder.Render(new(path, 0, 10, 7, Region: new(3, 4, 37, 23)));
            for (int y = 0; y < frame.Height; y++)
                for (int x = 0; x < frame.Width; x++)
                {
                    // Independent floating rectangle-intersection oracle; no product helper/weights are reused.
                    double left = 3 + x * 37.0 / frame.Width, right = 3 + (x + 1) * 37.0 / frame.Width;
                    double top = 4 + y * 23.0 / frame.Height, bottom = 4 + (y + 1) * 23.0 / frame.Height;
                    double sum = 0;
                    for (int sy = (int)Math.Floor(top); sy < Math.Ceiling(bottom); sy++)
                        for (int sx = (int)Math.Floor(left); sx < Math.Ceiling(right); sx++)
                            sum += Gray(sx, sy) * (Math.Min(right, sx + 1) - Math.Max(left, sx)) *
                                (Math.Min(bottom, sy + 1) - Math.Max(top, sy));
                    int expected = (int)Math.Round(sum / ((right - left) * (bottom - top)));
                    int offset = (y * frame.Width + x) * 4;
                    Assert.InRange(frame.Pixels[offset], Math.Max(0, expected - 1), Math.Min(255, expected + 1));
                    Assert.Equal(frame.Pixels[offset], frame.Pixels[offset + 1]);
                    Assert.Equal(frame.Pixels[offset], frame.Pixels[offset + 2]); Assert.Equal(255, frame.Pixels[offset + 3]);
                }
            var snapshot = capture.Snapshot();
            Assert.Contains(snapshot.Stages, stage => stage.Stage == "AreaCoverage");
            // Each touched source block is decompressed once, irrespective of overlap boundary taps.
            var decoded = Assert.Single(snapshot.Stages, stage => stage.Stage == "ReadDecodeCombined");
            Assert.Equal(tiled ? 6 : 8, decoded.Calls); // source rows4..26 touch strip indices1..8
            using var exclusive = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ThinLineSurvivesStrongReductionAndExactViewRetainsSourceSamples()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-Coverage-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "line.tif"); Write(path, 100, 100, 1, false, false, (x, y) => (byte)(x == 5 ? 0 : 255));
            using var decoder = new PageDecoder(); var small = decoder.Render(new(path, 0, 10, 10));
            for (int y = 0; y < 10; y++) Assert.Equal(230, small.Pixels[(y * 10) * 4]);
            using var capture = TiffDiagnostics.BeginRequest(true); var exact = decoder.Render(new(path, 0, 100, 100));
            Assert.Equal(0, exact.Pixels[5 * 4]); Assert.Equal(255, exact.Pixels[6 * 4]);
            Assert.DoesNotContain(capture.Snapshot().Stages, stage => stage.Stage == "AreaCoverage");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Write(string path, int width, int height, int bits, bool minisWhite, bool tiled, Func<int, int, byte> gray)
    {
        using var file = Tiff.Open(path, "w");
        file.SetField(TiffTag.IMAGEWIDTH, width); file.SetField(TiffTag.IMAGELENGTH, height);
        file.SetField(TiffTag.BITSPERSAMPLE, bits); file.SetField(TiffTag.SAMPLESPERPIXEL, 1);
        file.SetField(TiffTag.PHOTOMETRIC, minisWhite ? Photometric.MINISWHITE : Photometric.MINISBLACK);
        file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); file.SetField(TiffTag.COMPRESSION, Compression.PACKBITS);
        file.SetField(TiffTag.FILLORDER, FillOrder.MSB2LSB); file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
        void Set(byte[] row, int x, int sourceX, int sourceY)
        {
            byte value = gray(sourceX, sourceY); if (minisWhite) value = (byte)(255 - value);
            if (bits == 8) row[x] = value; else if (value != 0) row[x / 8] |= (byte)(1 << (7 - x % 8));
        }
        if (tiled)
        {
            file.SetField(TiffTag.TILEWIDTH, 16); file.SetField(TiffTag.TILELENGTH, 16); int stride = 16 * bits / 8;
            for (int y = 0; y < height; y += 16) for (int x = 0; x < width; x += 16)
            {
                byte[] tile = new byte[stride * 16];
                for (int iy = 0; iy < 16; iy++)
                {
                    byte[] row = new byte[stride];
                    for (int ix = 0; ix < 16; ix++) if (x + ix < width && y + iy < height) Set(row, ix, x + ix, y + iy);
                    row.CopyTo(tile, iy * stride);
                }
                Assert.True(file.WriteEncodedTile(file.ComputeTile(x, y, 0, 0), tile, tile.Length) > 0);
            }
        }
        else
        {
            file.SetField(TiffTag.ROWSPERSTRIP, 3);
            for (int y = 0; y < height; y++)
            {
                byte[] row = new byte[(width * bits + 7) / 8]; for (int x = 0; x < width; x++) Set(row, x, x, y);
                Assert.True(file.WriteScanline(row, y));
            }
        }
        Assert.True(file.WriteDirectory());
    }
}
