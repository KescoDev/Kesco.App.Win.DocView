using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

public sealed class CorpusProbe
{
    [Fact]
    public void ReportBoundedCorpusComparisonWithExplicitRecoveryStatus()
    {
        string? folder = Environment.GetEnvironmentVariable("DOCVIEW_EDGE_CORPUS");
        if (folder is null) return;
        var receipts = new List<object>(); int tested = 0;
        var structures = new HashSet<(long, int, int, int)>();
        foreach (string path in Directory.EnumerateFiles(folder, "*.tif", SearchOption.AllDirectories).OrderBy(p => new FileInfo(p).Length))
        {
            if (tested >= 6) break;
            long bytes = new FileInfo(path).Length;
            if (bytes is < 8000 or > 1_000_000) continue;
            using var source = Tiff.Open(path, "r")!;
            int width = source.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = source.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            if ((long)width * height > 4_000_000 || width > 4096 || height > 4096) continue;
            int compression = source.GetFieldDefaulted(TiffTag.COMPRESSION)[0].ToInt();
            if (!structures.Add((bytes, width, height, compression))) continue;
            int[] oracle = new int[width * height];
            try
            {
                if (!source.ReadRGBAImageOriented(width, height, oracle, Orientation.TOPLEFT))
                { receipts.Add(new { Sample = ++tested, Bytes = bytes, Width = width, Height = height, Compression = compression, Oracle = "Rejected" }); continue; }
            }
            catch (Exception error) when (error is NullReferenceException or InvalidOperationException or NotSupportedException)
            { receipts.Add(new { Sample = ++tested, Bytes = bytes, Width = width, Height = height, Compression = compression, Oracle = "Unavailable", ExceptionType = error.GetType().Name }); continue; }
            using var decoder = new PageDecoder();
            // Base-only makes this a decode comparison; it does not disable any product layer policy.
            var frame = decoder.Render(new(path, 0, width, height, Purpose: PageRenderPurpose.Thumbnail));
            int compared = 0, maximumDifference = 0;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                if (x != 0 && y != 0 && x != width - 1 && y != height - 1) continue;
                int rgba = oracle[y * width + x], offset = (y * width + x) * 4, white = 255 - (int)((uint)rgba >> 24);
                for (int c = 0; c < 3; c++) maximumDifference = Math.Max(maximumDifference,
                    Math.Abs(frame.Pixels[offset + c] - Math.Min(255, ((rgba >> ((2 - c) * 8)) & 255) + white)));
                Assert.Equal(255, frame.Pixels[offset + 3]); compared++;
            }
            if (!frame.HasMissingRasterBlocks) Assert.InRange(maximumDifference, 0, 3);
            receipts.Add(new { Sample = ++tested, Bytes = bytes, Width = width, Height = height,
                ComparedPerimeterPixels = compared, MaximumDifference = maximumDifference,
                frame.HasMissingRasterBlocks,
                Compression = source.GetFieldDefaulted(TiffTag.COMPRESSION)[0].ToInt(),
                Photometric = source.GetFieldDefaulted(TiffTag.PHOTOMETRIC)[0].ToInt(),
                SourceEdges = FrameEdgeSampling.Capture(width, height, width * 4, (x, y) => unchecked((uint)oracle[y * width + x])),
                Edges = FrameEdgeSampling.Capture(frame.Pixels, width, height) });
        }
        Assert.True(tested > 0);
        string? output = Environment.GetEnvironmentVariable("DOCVIEW_EDGE_CORPUS_RECEIPT");
        if (output is not null) File.WriteAllText(output, JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
    }
}
