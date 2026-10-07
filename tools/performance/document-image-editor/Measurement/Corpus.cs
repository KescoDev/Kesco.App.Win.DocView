using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.ImagingFixtures;

namespace DocView.EditorPerf.Measurement;

/// <summary>Streaming synthetic stress inputs. No full source-sized pixel array is allocated.</summary>
internal static class Corpus
{
    internal sealed record Item(string Name, string Format, int Pages, int Width, int Height, long Bytes, string Sha256);
    internal static async Task CreateAsync(string root)
    {
        var directory = Path.Combine(root, "corpus");
        if (Directory.Exists(directory)) throw new InvalidOperationException("Fresh corpus required.");
        Directory.CreateDirectory(directory);
        FixtureCorpus.Create(Path.Combine(directory, "small"));
        string historical = @"C:\docView_migration\TestCorpus\stress-v1\scan-200.tif";
        if (File.Exists(historical))
        {
            if (await HashAsync(historical) != "F6176B94A66938A83562FD0728431A2D631D61672AF07CABAA6F83345444125A") throw new InvalidDataException("Original hash mismatch.");
            File.Copy(historical, Path.Combine(directory, "scan-200.tif"));
        }
        else StressCorpus.Write(Path.Combine(directory, "scan-200.tif"), 1200, 1600, 200);
        StressCorpus.Write(Path.Combine(directory, "scan-1000.tif"), 1200, 1600, 1000);
        WriteMegaTiff(Path.Combine(directory, "mega-8.tif"));
        WritePdf(Path.Combine(directory, "vector-1000.pdf"), false);
        WritePdf(Path.Combine(directory, "mega-8.pdf"), true);
        var dimensions = new (string Name, string Format, int Pages, int Width, int Height)[]
        {
            ("scan-200.tif", "TIF", 200, 1200, 1600), ("scan-1000.tif", "TIF", 1000, 1200, 1600),
            ("mega-8.tif", "TIF", 8, 12000, 16000), ("vector-1000.pdf", "PDF", 1000, 600, 800),
            ("mega-8.pdf", "PDF", 8, 12000, 16000), ("small/color.tif", "TIF", 3, 1200, 1600),
            ("small/document.pdf", "PDF", 3, 600, 800), ("small/malformed.tif", "TIF", 1, 0, 0)
        };
        var items = new List<Item>();
        foreach (var item in dimensions)
        {
            string path = Path.Combine(directory, item.Name);
            if (new FileInfo(path).Length > 1024L * 1024 * 1024) throw new InvalidDataException("Production source bound exceeded.");
            items.Add(new(item.Name, item.Format, item.Pages, item.Width, item.Height, new FileInfo(path).Length, await HashAsync(path)));
        }
        if (items[0].Sha256 != "F6176B94A66938A83562FD0728431A2D631D61672AF07CABAA6F83345444125A") throw new InvalidDataException("Original hash mismatch.");
        await File.WriteAllTextAsync(Path.Combine(root, "corpus.json"), JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Fill(byte[] row, int y, int page, ref uint random)
    {
        for (int x = 0; x < row.Length; x++)
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            bool mark = (y % 80 is 30 or 31 && x > 30 && x < row.Length - 30) ||
                (y < 60 && x >= 40 && x < 680 && ((page + 1) & (1 << ((x - 40) / 40))) != 0);
            row[x] = (byte)((mark ? 30 : 244) + (random & 3));
        }
    }

    private static void WriteMegaTiff(string path)
    {
        using var file = Tiff.Open(path, "w") ?? throw new IOException();
        byte[] row = new byte[12000]; uint random = 0x6D2B79F5;
        for (int page = 0; page < 8; page++)
        {
            file.SetField(TiffTag.IMAGEWIDTH, 12000); file.SetField(TiffTag.IMAGELENGTH, 16000);
            file.SetField(TiffTag.SAMPLESPERPIXEL, 1); file.SetField(TiffTag.BITSPERSAMPLE, 8);
            file.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISBLACK); file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            file.SetField(TiffTag.COMPRESSION, Compression.LZW); file.SetField(TiffTag.ROWSPERSTRIP, 64);
            file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT); file.SetField(TiffTag.PAGENUMBER, page, 8);
            file.SetField(TiffTag.XRESOLUTION, 150d); file.SetField(TiffTag.YRESOLUTION, 150d); file.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            for (int y = 0; y < 16000; y++) { Fill(row, y, page, ref random); if (!file.WriteScanline(row, y)) throw new IOException(); }
            if (!file.WriteDirectory()) throw new IOException();
        }
    }

    // An indirect stream length lets Flate encode one scanline at a time directly into the file.
    // Large PDF pixels have the same seed and dimensions as TIFF, avoiding a tiny flat-colour substitute.
    private static void WritePdf(string path, bool raster)
    {
        using var file = new FileStream(path, FileMode.CreateNew);
        int pages = raster ? 8 : 1000, stride = raster ? 4 : 2, count = 3 + pages * stride;
        long[] offsets = new long[count];
        void Write(string value) => file.Write(Encoding.ASCII.GetBytes(value));
        void Begin(int id) { offsets[id] = file.Position; Write($"{id} 0 obj\n"); }
        Write("%PDF-1.4\n"); Begin(1); Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Begin(2); Write($"<< /Type /Pages /Count {pages} /Kids [");
        for (int p = 0; p < pages; p++) Write($"{3 + p * stride} 0 R ");
        Write("] >>\nendobj\n"); byte[] row = new byte[12000]; uint random = 0x6D2B79F5;
        for (int p = 0; p < pages; p++)
        {
            int page = 3 + p * stride, content = page + 1, image = page + 2, length = page + 3;
            Begin(page);
            Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources " +
                (raster ? $"<< /XObject << /Im0 {image} 0 R >> >> " : "<< >> ") + $"/Contents {content} 0 R >>\nendobj\n");
            var text = new StringBuilder();
            if (raster) text.Append("q 600 0 0 800 0 0 cm /Im0 Do Q\n");
            else
            {
                text.Append("0.12 0.24 0.45 rg 10 760 580 30 re f\n");
                for (int n = 0; n < 1500; n++)
                {
                    int x = (n * 37 + p * 7) % 570 + 10, y = (n * 53 + p * 11) % 740 + 10;
                    text.Append(CultureInfo.InvariantCulture, $"{n % 7 / 7d:F3} 0.5 0.2 rg {x} {y} 4 3 re f\n");
                }
            }
            string commands = text.ToString(); Begin(content);
            Write($"<< /Length {Encoding.ASCII.GetByteCount(commands)} >>\nstream\n{commands}endstream\nendobj\n");
            if (!raster) continue;
            Begin(image); Write($"<< /Type /XObject /Subtype /Image /Width 12000 /Height 16000 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode /Length {length} 0 R >>\nstream\n");
            long start = file.Position;
            using (var zip = new ZLibStream(file, CompressionLevel.Fastest, leaveOpen: true))
                for (int y = 0; y < 16000; y++) { Fill(row, y, p, ref random); zip.Write(row); }
            long bytes = file.Position - start; Write("\nendstream\nendobj\n"); Begin(length); Write($"{bytes}\nendobj\n");
        }
        long xref = file.Position; Write($"xref\n0 {count}\n0000000000 65535 f \n");
        for (int id = 1; id < count; id++) Write($"{offsets[id]:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    internal static async Task<string> HashAsync(string path)
    { await using var file = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
}
