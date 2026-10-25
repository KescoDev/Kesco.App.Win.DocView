using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed partial class TiffCoverageTests
{
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    public void OrientedPartialBlocksAndEdgeRoiMatchAuthoredPixels(int orientation)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-OrientedEdges-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            const int width = 43, height = 31;
            int ow = orientation >= 5 ? height : width, oh = orientation >= 5 ? width : height;
            // Construct the oriented image by placing each authored source pixel, independently
            // of the decoder's inverse rectangle mapping and raw-coordinate resampling.
            byte[] oriented = new byte[ow * oh * 3];
            byte Sample(int x, int y, int c) => x == width - 1 || y == height - 1 ? (byte)0 :
                x == 0 || y == 0 ? (byte)255 : (byte)((x * 7 + y * 11 + c * 53) % 256);
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int ox = orientation switch { 2 or 3 => width - 1 - x, 5 or 8 => y, 6 or 7 => height - 1 - y, _ => x };
                int oy = orientation switch { 3 or 4 => height - 1 - y, 5 or 6 => x, 7 or 8 => width - 1 - x, _ => y };
                for (int c = 0; c < 3; c++) oriented[(oy * ow + ox) * 3 + c] = Sample(x, y, c);
            }
            using var decoder = new PageDecoder();
            foreach (bool tiled in new[] { false, true })
            {
                string path = Path.Combine(root, tiled ? "tiles.tif" : "strips.tif");
                WriteEdgeFixture(path, width, height, 24, false, tiled, Sample, orientation);
                foreach (int inset in new[] { 0, 3 }) foreach (bool flipX in new[] { false, true })
                    foreach (bool flipY in new[] { false, true }) for (int turns = 0; turns < 4; turns++)
                        foreach (int limit in new[] { 43, 17, 71 })
                        {
                            var roi = new PageRenderRegion(inset, inset, ow - inset, oh - inset, flipX, flipY);
                            var frame = decoder.Render(new(path, 0, limit, limit, turns, Region: roi));
                            Assert.Equal(new RenderSourceGeometry(ow, oh, "Pixels", 0, turns), frame.SourceGeometry);
                            Assert.Equal(frame.Width * frame.Height * 4, frame.Pixels.Length);
                            int fw = turns % 2 == 0 ? frame.Width : frame.Height, fh = turns % 2 == 0 ? frame.Height : frame.Width;
                            Assert.Equal((int)(roi.Width * limit / Math.Max(roi.Width, roi.Height)), fw);
                            Assert.Equal((int)(roi.Height * limit / Math.Max(roi.Width, roi.Height)), fh);
                            for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++)
                            {
                                double sx = Math.Clamp((x + .5) * roi.Width / fw - .5, 0, roi.Width - 1);
                                double sy = Math.Clamp((y + .5) * roi.Height / fh - .5, 0, roi.Height - 1);
                                if (flipX) sx = roi.Width - 1 - sx;
                                if (flipY) sy = roi.Height - 1 - sy;
                                sx += inset; sy += inset;
                                var (dx, dy) = turns switch { 1 => (fh - 1 - y, x), 2 => (fw - 1 - x, fh - 1 - y), 3 => (y, fw - 1 - x), _ => (x, y) };
                                int dest = (dy * frame.Width + dx) * 4;
                                for (int c = 0; c < 3; c++)
                                {
                                    int x0 = (int)sx, y0 = (int)sy, x1 = Math.Min(x0 + 1, ow - 1), y1 = Math.Min(y0 + 1, oh - 1);
                                    double fx = sx - x0, fy = sy - y0;
                                    byte At(int xx, int yy) => oriented[(yy * ow + xx) * 3 + 2 - c];
                                    double expected = (At(x0, y0) * (1 - fx) + At(x1, y0) * fx) * (1 - fy) +
                                        (At(x0, y1) * (1 - fx) + At(x1, y1) * fx) * fy;
                                    Assert.True(Math.Abs(frame.Pixels[dest + c] - Math.Round(expected)) <= 1,
                                        $"orientation={orientation}, tiled={tiled}, inset={inset}, flips={flipX}/{flipY}, turns={turns}, limit={limit}, pixel={x}/{y}/{c}: {frame.Pixels[dest + c]} != {expected}");
                                }
                                Assert.Equal(255, frame.Pixels[dest + 3]);
                            }
                        }
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void TransparentAndRealOpaqueEdgesSurvivePartialRgbaBlocks(bool tiled, bool associated)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-AlphaEdges-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            const int width = 43, height = 31;
            string path = Path.Combine(root, "alpha.tif");
            // Right is transparent black (must display white), bottom is actual opaque black.
            int Alpha(int x, int y) => y == height - 1 ? 255 : x == width - 1 ? 0 : 128;
            int Color(int x, int y, int c) => y == height - 1 || x == width - 1 ? 0 : 40 + c * 60;
            using (var file = Tiff.Open(path, "w")!)
            {
                file.SetField(TiffTag.IMAGEWIDTH, width); file.SetField(TiffTag.IMAGELENGTH, height);
                file.SetField(TiffTag.BITSPERSAMPLE, 8); file.SetField(TiffTag.SAMPLESPERPIXEL, 4);
                file.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
                file.SetField(TiffTag.EXTRASAMPLES, 1, new[] { associated ? ExtraSample.ASSOCALPHA : ExtraSample.UNASSALPHA });
                file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); file.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
                int bw = tiled ? 16 : width, bh = tiled ? 16 : 5;
                if (tiled) { file.SetField(TiffTag.TILEWIDTH, bw); file.SetField(TiffTag.TILELENGTH, bh); }
                else file.SetField(TiffTag.ROWSPERSTRIP, bh);
                for (int by = 0; by < height; by += bh) for (int bx = 0; bx < width; bx += bw)
                {
                    int rows = tiled ? bh : Math.Min(bh, height - by);
                    byte[] data = new byte[bw * rows * 4];
                    // Opaque black padding differs from the transparent right edge.
                    for (int i = 3; i < data.Length; i += 4) data[i] = 255;
                    for (int y = 0; y < rows && by + y < height; y++) for (int x = 0; x < bw && bx + x < width; x++)
                    {
                        int a = Alpha(bx + x, by + y), offset = (y * bw + x) * 4;
                        for (int c = 0; c < 3; c++) data[offset + c] = (byte)(associated ? (Color(bx + x, by + y, c) * a + 127) / 255 : Color(bx + x, by + y, c));
                        data[offset + 3] = (byte)a;
                    }
                    Assert.True(tiled ? file.WriteEncodedTile(file.ComputeTile(bx, by, 0, 0), data, data.Length) > 0 : file.WriteEncodedStrip(by / bh, data, data.Length) > 0);
                }
                Assert.True(file.WriteDirectory());
            }
            using var decoder = new PageDecoder();
            for (int turns = 0; turns < 4; turns++) foreach (int limit in new[] { 43, 17, 71 })
            {
                var frame = decoder.Render(new(path, 0, limit, limit, turns));
                int fw = turns % 2 == 0 ? frame.Width : frame.Height, fh = turns % 2 == 0 ? frame.Height : frame.Width;
                Assert.Equal(limit, fw); Assert.Equal(height * limit / width, fh);
                for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++)
                {
                    double sx = Math.Clamp((x + .5) * width / fw - .5, 0, width - 1), sy = Math.Clamp((y + .5) * height / fh - .5, 0, height - 1);
                    int x0 = (int)sx, y0 = (int)sy, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
                    double fx = sx - x0, fy = sy - y0;
                    var (dx, dy) = turns switch { 1 => (fh - 1 - y, x), 2 => (fw - 1 - x, fh - 1 - y), 3 => (y, fw - 1 - x), _ => (x, y) };
                    int dest = (dy * frame.Width + dx) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        double At(int xx, int yy) => Color(xx, yy, 2 - c) * Alpha(xx, yy) / 255.0 + 255 - Alpha(xx, yy);
                        double expected = (At(x0, y0) * (1 - fx) + At(x1, y0) * fx) * (1 - fy) + (At(x0, y1) * (1 - fx) + At(x1, y1) * fx) * fy;
                        Assert.InRange(Math.Abs(frame.Pixels[dest + c] - Math.Round(expected)), 0, 1);
                    }
                    Assert.Equal(255, frame.Pixels[dest + 3]);
                }
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
