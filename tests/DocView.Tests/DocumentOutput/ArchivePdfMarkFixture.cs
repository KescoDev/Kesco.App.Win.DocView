using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DocView.Imaging.Contracts;

namespace DocView.Tests;

/// <summary>Valid byte-stream fixtures with actual uncompressed image payload and optional compressed information object.</summary>
internal static class ArchivePdfMarkFixture
{
    internal static (NativeOutputPlan Plan, PreparedNativeOutput Receipt) Create(string original, string output, int count, bool large, bool compressedInfo = false)
    {
        int content = 3 + count, image = content + 1, font = image + 1, info = font + 1, annotation = info + 1, size = annotation + 1;
        var offsets = new long[size];
        using (var file = File.Create(original))
        {
            void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
            void Object(int id, string text) { offsets[id] = file.Position; Write($"{id} 0 obj\n{text}\nendobj\n"); }
            Write("%PDF-1.5\n%\xE2\xE3\xCF\xD3\n");
            Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            Object(2, $"<< /Type /Pages /Count {count} /Kids [ {string.Join(' ', Enumerable.Range(3, count).Select(id => $"{id} 0 R"))} ] >>");
            for (int index = 0; index < count; index++) Object(3 + index,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 72 72] /Resources << /XObject << /Im0 {image} 0 R >> /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R" + (index == 0 ? $" /Annots [{annotation} 0 R]" : "") + " >>");
            string operators = "q 20 0 0 20 0 0 cm /Im0 Do Q\n0 0 1 RG 2 2 65 65 re S\nBT /F1 8 Tf 4 40 Td (kept vector text) Tj ET\n";
            Object(content, $"<< /Length {operators.Length} >>\nstream\n{operators}endstream");
            offsets[image] = file.Position; int width = large ? 11000 : 64, height = large ? 6500 : 64;
            long payload = (long)width * height;
            Write($"{image} 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceGray /BitsPerComponent 8 /Length {payload} >>\nstream\n");
            byte[] buffer = Enumerable.Range(0, 64 * 1024).Select(n => (byte)(n % 251)).ToArray();
            while (payload > 0) { int bytes = (int)Math.Min(payload, buffer.Length); file.Write(buffer, 0, bytes); payload -= bytes; }
            Write("\nendstream\nendobj\n");
            Object(font, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            string keywords = "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("existing keywords Ω")) + ">";
            string information = $"<< /Keywords {keywords} /Title (preserved title) /Cust#6Fm << /Nested (escaped \\( sentinel \\)) /Array [42 false <00FF>] >> >>";
            Object(info, information); Object(annotation, "<< /Type /Annot /Subtype /Text /Rect [2 2 12 12] /Contents (preserved note) >>");
            long xref = file.Position;
            Write($"xref\n0 {size}\n0000000000 65535 f \n");
            for (int id = 1; id < size; id++) Write(offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write($"trailer\n<< /Size {size} /Root 1 0 R /Info {info} 0 R /ID [<0123456789ABCDEF0123456789ABCDEF> <FEDCBA9876543210FEDCBA9876543210>] >>\nstartxref\n{xref}\n%%EOF\n");
            if (compressedInfo)
            {
                string header = $"{info} 0 "; byte[] objectBytes = Compress(Encoding.Latin1.GetBytes(header + information));
                int objectStream = size, xrefStream = size + 1; long objectOffset = file.Position;
                ObjectStream(objectStream, $"/Type /ObjStm /N 1 /First {header.Length}", objectBytes);
                long xrefOffset = file.Position;
                byte[][] rows = [Row(2, objectStream, 0), Row(1, objectOffset, 0), Row(1, xrefOffset, 0)];
                using var encoded = new MemoryStream(); byte[] previous = new byte[7];
                foreach (var row in rows) { encoded.WriteByte(2); for (int n = 0; n < 7; n++) encoded.WriteByte(unchecked((byte)(row[n] - previous[n]))); previous = row; }
                ObjectStream(xrefStream, $"/Type /XRef /Size {size + 2} /Root 1 0 R /Info {info} 0 R /Prev {xref} /W [1 4 2] /Index [{info} 1 {objectStream} 2] /DecodeParms << /Predictor 12 /Columns 7 >>", Compress(encoded.ToArray()));
                Write($"startxref\n{xrefOffset}\n%%EOF\n");
                void ObjectStream(int id, string properties, byte[] bytes)
                { Write($"{id} 0 obj\n<< {properties} /Length {bytes.Length} /Filter /FlateDecode >>\nstream\n"); file.Write(bytes); Write("\nendstream\nendobj\n"); }
            }
        }
        File.Copy(original, output);
        var pages = Enumerable.Range(0, count).Select(index => new NativeEditingPage(index, 72, 72, null, null,
            Pdf: new(0, new(0, 0, 72, 72), null, new(0, 0, 72, 72)))).ToImmutableArray();
        long length = new FileInfo(original).Length; string hash = Hash(original);
        var plan = new NativeOutputPlan([new(original, length, count, hash)], pages.Select(page => new NativeOutputPage(0, page, new(0, 0, 72, 72), 0)).ToImmutableArray(), output)
        { ReleaseMark = new(1, 1, 1) };
        return (plan, new(length, hash, count, true, pages));
    }
    private static byte[] Compress(byte[] input)
    { using var output = new MemoryStream(); using (var compressor = new ZLibStream(output, CompressionLevel.SmallestSize, true)) compressor.Write(input); return output.ToArray(); }
    private static byte[] Row(int type, long location, int generation) => [(byte)type, (byte)(location >> 24), (byte)(location >> 16), (byte)(location >> 8), (byte)location, (byte)(generation >> 8), (byte)generation];
    internal static string Hash(string path, long? prefix = null)
    {
        using var file = File.OpenRead(path); using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[64 * 1024]; long remaining = prefix ?? file.Length;
        while (remaining > 0) { int count = file.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining)); if (count == 0) throw new EndOfStreamException(); hash.AppendData(buffer, 0, count); remaining -= count; }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
