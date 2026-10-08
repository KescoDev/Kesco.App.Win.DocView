using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging.Contracts;

namespace DocView.EditorPerf.Measurement;

/// <summary>Benchmark-only grayscale strip sampling; identical bilinear rounding, four raw strip buffers, no full raster.</summary>
/// <remarks>Restricted to this synthetic 8-bit MINISBLACK, TOPLEFT, one-sample strip corpus. No claim for other
/// source colours/orientations/annotations. Production would need guarded dispatch and the existing fallback.</remarks>
internal static class GrayTiffExperiment
{
    internal static async Task RunAsync(string root, bool spanLzw = false)
    {
        using var journal = new Journal(root, spanLzw ? "tiff-lzw" : "tiff-gray");
        if (spanLzw) LocalLzwStripExperiment.Check(root, journal);
        var baseline = File.ReadLines(Path.Combine(root, "measure-operations.jsonl")).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        foreach (var item in items.Where(i => i.Name is "scan-200.tif" or "scan-1000.tif" or "mega-8.tif"))
            foreach (int edge in new[] { 320, 1600 })
                for (int repeat = 0; repeat < (item.Width > 4096 ? 3 : 20); repeat++)
                {
                    int page = new[] { 0, item.Pages - 1, item.Pages / 2, 0 }[repeat % 4];
                    var result = await journal.MeasureAsync(item.Name, $"local-{(spanLzw ? "span-lzw-gray8" : "gray8")}-{(edge == 320 ? "thumbnail" : "page")}", repeat,
                        () => Task.FromResult<PageFrame?>(Render(Path.Combine(root, "corpus", item.Name), page, edge, spanLzw)));
                    if (result is null) throw new InvalidDataException();
                    string hash = Convert.ToHexString(SHA256.HashData(result.Pixels));
                    string scenario = edge == 320 ? repeat == 0 ? "viewer-thumbnail-process-cold" : "viewer-thumbnail-persistent" : "viewer-page-persistent";
                    var expected = baseline.Single(row => row.TryGetProperty("Corpus", out var corpus) && corpus.GetString() == item.Name &&
                        row.GetProperty("Scenario").GetString() == scenario && row.GetProperty("Iteration").GetInt32() == repeat);
                    if (expected.GetProperty("PixelSha256").GetString() != hash) throw new InvalidDataException("Baseline pixel mismatch.");
                }
        journal.Evidence(new { Scenario = "gray8-fidelity", AllComparedFramesEqual = true, FrameComparisons = 86, FullSourceRasterAllocated = false, MaximumRawStripBuffers = 4, SpanLzw = spanLzw });
    }

    private static PageFrame Render(string path, int page, int edge, bool spanLzw)
    {
        var watch = Stopwatch.StartNew(); using var file = Tiff.Open(path, "r") ?? throw new IOException();
        int count = file.NumberOfDirectories(); if (!file.SetDirectory((short)page)) throw new InvalidDataException();
        int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if (file.IsTiled() || file.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt() != 8 ||
            file.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt() != 1 ||
            file.GetFieldDefaulted(TiffTag.PHOTOMETRIC)[0].ToInt() != (int)Photometric.MINISBLACK ||
            file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1) throw new NotSupportedException();
        int rows = file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt();
        if (rows is < 1 or > 64 || width > 12000 || height > 16000) throw new NotSupportedException();
        var size = PageProtocol.Fit(width, height, edge, edge); byte[] pixels = new byte[size.Width * size.Height * 4];
        var lzw = spanLzw ? new LocalLzwStripExperiment() : null; byte[] compressed = [];
        if (spanLzw && (file.GetFieldDefaulted(TiffTag.COMPRESSION)[0].ToInt() != (int)Compression.LZW ||
            file.GetFieldDefaulted(TiffTag.PREDICTOR)[0].ToInt() != 1 || file.GetFieldDefaulted(TiffTag.FILLORDER)[0].ToInt() != 1)) throw new NotSupportedException();
        var taps = new (int First, int Second, double Fraction)[size.Width];
        for (int x = 0; x < size.Width; x++)
        {
            double source = Math.Clamp((x + .5) / size.Width * width - .5, 0, width - 1);
            int first = (int)source; taps[x] = (first, Math.Min(first + 1, width - 1), source - first);
        }
        var cache = new Dictionary<int, (byte[] Pixels, long Age)>(); long age = 0;
        byte[] Strip(int y)
        {
            int strip = file.ComputeStrip(y, 0);
            if (!cache.TryGetValue(strip, out var entry))
            {
                byte[] buffer;
                if (cache.Count == 4) { var oldest = cache.MinBy(p => p.Value.Age); cache.Remove(oldest.Key); buffer = oldest.Value.Pixels; }
                else buffer = new byte[width * rows];
                int expected = width * Math.Min(rows, height - y / rows * rows);
                if (lzw is null)
                {
                    int decoded = file.ReadEncodedStrip(strip, buffer, 0, buffer.Length);
                    if (decoded != expected) throw new InvalidDataException();
                }
                else
                {
                    int rawSize = checked((int)file.RawStripSize(strip));
                    if (rawSize is < 1 or > 2 * 1024 * 1024) throw new InvalidDataException();
                    if (compressed.Length < rawSize) compressed = new byte[rawSize];
                    if (file.ReadRawStrip(strip, compressed, 0, rawSize) != rawSize) throw new InvalidDataException();
                    lzw.Decode(compressed.AsSpan(0, rawSize), buffer.AsSpan(0, expected));
                }
                entry = (buffer, 0);
            }
            cache[strip] = (entry.Pixels, ++age); return entry.Pixels;
        }
        var packed = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        for (int y = 0; y < size.Height; y++)
        {
            if (spanLzw && size.Width == width && size.Height == height)
            {
                byte[] raw = Strip(y); int rowOffset = y % rows * width;
                for (int x = 0; x < width; x++) packed[y * width + x] = 0xff000000u | raw[rowOffset + x] * 0x010101u;
                continue;
            }
            double source = Math.Clamp((y + .5) / size.Height * height - .5, 0, height - 1);
            int first = (int)source, second = Math.Min(first + 1, height - 1); double fraction = source - first;
            byte[] a = Strip(first), b = Strip(second); int firstOffset = first % rows * width, secondOffset = second % rows * width;
            for (int x = 0; x < size.Width; x++)
            {
                var (left, right, fx) = taps[x];
                double top = a[firstOffset + left] * (1 - fx) + a[firstOffset + right] * fx;
                double bottom = b[secondOffset + left] * (1 - fx) + b[secondOffset + right] * fx;
                byte value = (byte)Math.Clamp((int)Math.Round(top * (1 - fraction) + bottom * fraction), 0, 255);
                packed[y * size.Width + x] = 0xff000000u | value * 0x010101u;
            }
        }
        return new(count, size.Width, size.Height, pixels, watch.ElapsedMilliseconds);
    }
}
