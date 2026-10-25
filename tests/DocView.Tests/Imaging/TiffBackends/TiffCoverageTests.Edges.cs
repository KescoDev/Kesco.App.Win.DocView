using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed partial class TiffCoverageTests
{
    [Fact]
    public void EdgeMeasurementsAreExplicitlyEnabledAndBoundedWithoutChangingPixels()
    {
        int taps = 0;
        var bounded = FrameEdgeSampling.Capture(200000, 200000, 800000, (x, y) => { taps++; return 0xff000000; });
        Assert.Equal(512, taps); Assert.Equal(128, bounded.RightDark); Assert.Equal(255, bounded.MinimumAlpha);
        var partial = new FrameEdgeAccumulator(200000, 200000, 800000);
        partial.Observe(10, 10, 16, 16, (_, _) => throw new InvalidOperationException("Interior must not be sampled"));
        Assert.False(partial.Snapshot().Complete); Assert.Equal(0, partial.Snapshot().TopObserved); Assert.Equal(-1, partial.Snapshot().MinimumAlpha);
        partial.Observe(0, 0, 16, 16, (_, _) => 0xff000000);
        Assert.Equal(1, partial.Snapshot().TopObserved); Assert.Equal(1, partial.Snapshot().TopDark); Assert.False(partial.Snapshot().Complete);
        string root = Path.Combine(Path.GetTempPath(), "DocView-EdgeDiag-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "white.tif"); WriteEdgeFixture(path, 43, 31, 1, true, true, (_, _, _) => 255);
            using var diagnostics = TiffDiagnostics.BeginRequest(false); using var decoder = new PageDecoder();
            var frame = decoder.Render(new(path, 0, 17, 17)); diagnostics.CaptureTransportFrame(frame);
            var captured = diagnostics.Snapshot();
            if (Environment.GetEnvironmentVariable("DOCVIEW_EDGE_DIAGNOSTIC_RECEIPT") is { } receipt)
                File.WriteAllText(receipt, System.Text.Json.JsonSerializer.Serialize(captured, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Assert.All(frame.Pixels, value => Assert.Equal(255, value));
            if (Environment.GetEnvironmentVariable("DOCVIEW_TIFF_EDGE_DIAGNOSTICS") == "1")
            {
                Assert.NotNull(captured.Edges); Assert.InRange(captured.Edges.Stages.Length, 1, 8);
                Assert.Contains(captured.Edges.Stages, stage => stage.Stage == "DecodedSourceRgba");
                Assert.All(captured.Edges.Stages, stage =>
                {
                    Assert.InRange(stage.Samples.HorizontalSamples * 2 + stage.Samples.VerticalSamples * 2, 1, 512);
                    Assert.Equal(0, stage.Samples.RightDark); Assert.Equal(0, stage.Samples.BottomDark);
                    Assert.Equal(255, stage.Samples.MinimumAlpha); Assert.Equal(255, stage.Samples.MaximumAlpha);
                });
            }
            else Assert.Null(captured.Edges);
            Assert.InRange(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(captured).Length, 1, 4096);
        }
        finally { Directory.Delete(root, true); }
    }
    [Theory]
    [InlineData(1, false, false)] [InlineData(1, true, false)]
    [InlineData(1, false, true)] [InlineData(1, true, true)]
    [InlineData(8, false, false)] [InlineData(8, true, true)]
    [InlineData(24, false, false)] [InlineData(24, false, true)]
    public void PartialBlocksAndPackedPaddingStayOutsideUsefulPixels(int bits, bool minisWhite, bool tiled)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-Edges-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            const int width = 43, height = 31;
            using var decoder = new PageDecoder();
            foreach (bool realBlackEdge in new[] { false, true })
            {
                string path = Path.Combine(root, realBlackEdge ? "content.tif" : "padding.tif");
                byte Sample(int x, int y, int channel)
                {
                    if (realBlackEdge && (x == width - 1 || y == height - 1)) return 0;
                    if (x == 0 || y == 0 || x == width - 1 || y == height - 1) return 255;
                    if (x == 7 || y == 9) return bits == 24 ? (byte)(channel * 61) : (byte)0;
                    return 255;
                }
                WriteEdgeFixture(path, width, height, bits, minisWhite, tiled, Sample);
                for (int turns = 0; turns < 4; turns++)
                    foreach (int limit in new[] { 43, 17, 71 })
                    {
                        var frame = decoder.Render(new(path, 0, limit, limit, turns));
                        int rawWidth = turns % 2 == 0 ? frame.Width : frame.Height;
                        int rawHeight = turns % 2 == 0 ? frame.Height : frame.Width;
                        bool area = bits != 24 && rawWidth <= width && rawHeight <= height && (rawWidth < width || rawHeight < height);
                        for (int y = 0; y < rawHeight; y++) for (int x = 0; x < rawWidth; x++)
                        {
                            var (dx, dy) = turns switch { 1 => (rawHeight - 1 - y, x), 2 => (rawWidth - 1 - x, rawHeight - 1 - y), 3 => (y, rawWidth - 1 - x), _ => (x, y) };
                            int offset = (dy * frame.Width + dx) * 4;
                            for (int channel = 0; channel < 3; channel++)
                            {
                                // Oracle uses the authored samples, never either codec or a product sampling helper.
                                double expected;
                                if (area)
                                {
                                    double left = x * (double)width / rawWidth, right = (x + 1) * (double)width / rawWidth;
                                    double top = y * (double)height / rawHeight, bottom = (y + 1) * (double)height / rawHeight;
                                    double sum = 0;
                                    for (int sy = (int)Math.Floor(top); sy < Math.Ceiling(bottom); sy++)
                                        for (int sx = (int)Math.Floor(left); sx < Math.Ceiling(right); sx++)
                                            sum += Sample(sx, sy, 2 - channel) * (Math.Min(right, sx + 1) - Math.Max(left, sx)) * (Math.Min(bottom, sy + 1) - Math.Max(top, sy));
                                    expected = sum / ((right - left) * (bottom - top));
                                }
                                else
                                {
                                    double sx = Math.Clamp((x + .5) * width / rawWidth - .5, 0, width - 1);
                                    double sy = Math.Clamp((y + .5) * height / rawHeight - .5, 0, height - 1);
                                    int x0 = (int)sx, y0 = (int)sy, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
                                    double fx = sx - x0, fy = sy - y0;
                                    expected = (Sample(x0, y0, 2 - channel) * (1 - fx) + Sample(x1, y0, 2 - channel) * fx) * (1 - fy) +
                                        (Sample(x0, y1, 2 - channel) * (1 - fx) + Sample(x1, y1, 2 - channel) * fx) * fy;
                                }
                                Assert.InRange(Math.Abs(frame.Pixels[offset + channel] - Math.Round(expected)), 0, 1);
                            }
                            Assert.Equal(255, frame.Pixels[offset + 3]);
                        }
                    }
            }
        }
        finally { Directory.Delete(root, true); }
    }

    private static void WriteEdgeFixture(string path, int width, int height, int bits, bool minisWhite, bool tiled, Func<int, int, int, byte> sample, int orientation = 1)
    {
        int channels = bits == 24 ? 3 : 1, precision = bits == 24 ? 8 : bits;
        using var file = Tiff.Open(path, "w")!;
        file.SetField(TiffTag.IMAGEWIDTH, width); file.SetField(TiffTag.IMAGELENGTH, height);
        file.SetField(TiffTag.BITSPERSAMPLE, precision); file.SetField(TiffTag.SAMPLESPERPIXEL, channels);
        file.SetField(TiffTag.PHOTOMETRIC, channels == 3 ? Photometric.RGB : minisWhite ? Photometric.MINISWHITE : Photometric.MINISBLACK);
        file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); file.SetField(TiffTag.FILLORDER, FillOrder.MSB2LSB);
        file.SetField(TiffTag.ORIENTATION, (Orientation)orientation);
        file.SetField(TiffTag.COMPRESSION, bits == 1 && !tiled ? Compression.CCITTFAX4 : tiled ? Compression.ADOBE_DEFLATE : Compression.PACKBITS);
        int blockWidth = tiled ? 16 : width, blockHeight = tiled ? 16 : 5;
        if (tiled) { file.SetField(TiffTag.TILEWIDTH, blockWidth); file.SetField(TiffTag.TILELENGTH, blockHeight); }
        else file.SetField(TiffTag.ROWSPERSTRIP, blockHeight);
        int stride = (blockWidth * bits + 7) / 8;
        for (int by = 0; by < height; by += blockHeight) for (int bx = 0; bx < width; bx += blockWidth)
        {
            int rows = tiled ? blockHeight : Math.Min(blockHeight, height - by);
            // Padding is deliberately black, opposite to the authored white margin.
            byte[] data = Enumerable.Repeat(minisWhite ? (byte)255 : (byte)0, stride * rows).ToArray();
            for (int y = 0; y < rows && by + y < height; y++) for (int x = 0; x < blockWidth && bx + x < width; x++)
                for (int c = 0; c < channels; c++)
                {
                    byte value = sample(bx + x, by + y, c); if (minisWhite) value = (byte)(255 - value);
                    if (precision == 8) data[y * stride + x * channels + c] = value;
                    else
                    {
                        int index = y * stride + x / 8, mask = 1 << (7 - x % 8);
                        data[index] = (byte)((data[index] & ~mask) | (value == 0 ? 0 : mask));
                    }
                }
            Assert.True(tiled ? file.WriteEncodedTile(file.ComputeTile(bx, by, 0, 0), data, data.Length) > 0 :
                file.WriteEncodedStrip(by / blockHeight, data, data.Length) > 0);
        }
        Assert.True(file.WriteDirectory());
    }
}
