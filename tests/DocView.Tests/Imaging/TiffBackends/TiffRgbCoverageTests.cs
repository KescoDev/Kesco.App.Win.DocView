using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed class TiffRgbCoverageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-RgbCoverage-" + Guid.NewGuid().ToString("N"));
    public TiffRgbCoverageTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void FractionalRgbCoverageMatchesIndependentAreaOracle(bool tiled, bool neutral)
    {
        byte Value(int x, int y, int channel) => (byte)((x * 11 + y * 19 + (neutral ? 0 : channel * 67)) % 256);
        string path = Write(43, 31, tiled, Value);
        using var decoder = new PageDecoder(); using var diagnostics = TiffDiagnostics.BeginRequest();
        var frame = decoder.Render(new(path, 0, 10, 7, Region: new(3, 4, 37, 23), Purpose: PageRenderPurpose.Thumbnail));
        for (int y = 0; y < frame.Height; y++) for (int x = 0; x < frame.Width; x++)
        {
            double left = 3 + x * 37.0 / frame.Width, right = 3 + (x + 1) * 37.0 / frame.Width;
            double top = 4 + y * 23.0 / frame.Height, bottom = 4 + (y + 1) * 23.0 / frame.Height;
            for (int channel = 0; channel < 3; channel++)
            {
                double sum = 0;
                for (int sy = (int)Math.Floor(top); sy < Math.Ceiling(bottom); sy++)
                    for (int sx = (int)Math.Floor(left); sx < Math.Ceiling(right); sx++)
                        sum += Value(sx, sy, channel) * (Math.Min(right, sx + 1) - Math.Max(left, sx)) * (Math.Min(bottom, sy + 1) - Math.Max(top, sy));
                int expected = (int)Math.Round(sum / ((right - left) * (bottom - top)));
                Assert.InRange(frame.Pixels[(y * frame.Width + x) * 4 + 2 - channel], Math.Max(0, expected - 1), Math.Min(255, expected + 1));
            }
            Assert.Equal(255, frame.Pixels[(y * frame.Width + x) * 4 + 3]);
        }
        var trace = diagnostics.Snapshot(); Assert.Contains(trace.Stages, stage => stage.Stage == "AreaCoverage");
        Assert.Equal(tiled ? 6 : 8, Assert.Single(trace.Stages, stage => stage.Stage == "ReadDecodeCombined").Calls);
    }

    [Theory]
    [InlineData(5)] [InlineData(6)]
    public void ThinColoredLineRetainsCoverageRegardlessOfSamplingPhase(int column)
    {
        string path = Write(100, 100, false, (x, _, channel) => (byte)(x == column && channel != 0 ? 0 : 255));
        using var decoder = new PageDecoder();
        var thumbnail = decoder.Render(new(path, 0, 10, 10, Purpose: PageRenderPurpose.Thumbnail));
        for (int row = 0; row < 10; row++) Assert.Equal(new byte[] { 230, 230, 255, 255 }, thumbnail.Pixels.AsSpan(row * 10 * 4, 4).ToArray());
        using var trace = TiffDiagnostics.BeginRequest();
        _ = decoder.Render(new(path, 0, 10, 10, Purpose: PageRenderPurpose.Page));
        Assert.DoesNotContain(trace.Snapshot().Stages, stage => stage.Stage == "AreaCoverage");
    }

    [Fact]
    public void ThumbnailRotationAndExactSizeKeepTheirExistingGeometry()
    {
        string path = Write(40, 60, false, (x, y, channel) => (byte)(x < 20 && y < 30 ? channel * 100 : 255));
        using var decoder = new PageDecoder();
        var ordinary = decoder.Render(new(path, 0, 10, 15, Purpose: PageRenderPurpose.Thumbnail));
        var rotated = decoder.Render(new(path, 0, 15, 10, QuarterTurns: 1, Purpose: PageRenderPurpose.Thumbnail));
        for (int y = 0; y < ordinary.Height; y++) for (int x = 0; x < ordinary.Width; x++)
            Assert.Equal(ordinary.Pixels.AsSpan((y * ordinary.Width + x) * 4, 4).ToArray(),
                rotated.Pixels.AsSpan((x * rotated.Width + ordinary.Height - 1 - y) * 4, 4).ToArray());
        var exact = decoder.Render(new(path, 0, 40, 60, Purpose: PageRenderPurpose.Thumbnail));
        Assert.Equal(new byte[] { 200, 100, 0, 255 }, exact.Pixels.AsSpan(0, 4).ToArray());
    }

    private string Write(int width, int height, bool tiled, Func<int, int, int, byte> value)
    {
        string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tif");
        using var file = Tiff.Open(path, "wl")!;
        file.SetField(TiffTag.IMAGEWIDTH, width); file.SetField(TiffTag.IMAGELENGTH, height);
        file.SetField(TiffTag.SAMPLESPERPIXEL, 3); file.SetField(TiffTag.BITSPERSAMPLE, 8);
        file.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        file.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
        if (tiled)
        {
            file.SetField(TiffTag.TILEWIDTH, 16); file.SetField(TiffTag.TILELENGTH, 16);
            for (int y = 0; y < height; y += 16) for (int x = 0; x < width; x += 16)
            {
                byte[] tile = new byte[16 * 16 * 3];
                for (int dy = 0; dy < 16; dy++) for (int dx = 0; dx < 16; dx++) for (int c = 0; c < 3; c++)
                    tile[(dy * 16 + dx) * 3 + c] = value(x + dx, y + dy, c);
                Assert.True(file.WriteEncodedTile(file.ComputeTile(x, y, 0, 0), tile, tile.Length) > 0);
            }
        }
        else
        {
            file.SetField(TiffTag.ROWSPERSTRIP, 3);
            for (int y = 0; y < height; y++)
            {
                byte[] row = new byte[width * 3];
                for (int x = 0; x < width; x++) for (int c = 0; c < 3; c++) row[x * 3 + c] = value(x, y, c);
                Assert.True(file.WriteScanline(row, y));
            }
        }
        Assert.True(file.WriteDirectory()); return path;
    }
}
