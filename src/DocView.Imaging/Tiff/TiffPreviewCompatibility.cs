using System.Buffers.Binary;
using System.IO.Compression;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Ограниченная совместимость чтения ошибочно помеченных прежних сжатых полос.</summary>
/// <remarks>Never used by an output writer. Metadata normalization requires codec signatures or a unique
/// TIFF6 subsampling layout matching complete checksum-verified streams. Short RGB strips retain only
/// whole independently decompressed rows and report missing pixels. No arbitrary decoder errors are ignored.</remarks>
internal sealed class TiffPreviewCompatibility
{
    private const int Limit = 32 * 1024 * 1024;
    private readonly Stream source;
    private readonly uint[] offsets, counts;
    private readonly int width, height, rows, predictor;
    private readonly bool rgb;
    private bool jpeg;

    private TiffPreviewCompatibility(Stream source, uint[] offsets, uint[] counts, int width, int height, int rows, int predictor, bool rgb)
    { this.source = source; this.offsets = offsets; this.counts = counts; this.width = width; this.height = height; this.rows = rows; this.predictor = predictor; this.rgb = rgb; }

    internal static TiffPreviewCompatibility? Inspect(Tiff file, Stream source, int width, int height)
    {
        int compression = file.GetFieldDefaulted(TiffTag.COMPRESSION)[0].ToInt();
        int photo = file.GetField(TiffTag.PHOTOMETRIC)?[0].ToInt() ?? -1;
        if (file.IsTiled() || compression is not (8 or 32946) || photo is not (2 or 6) ||
            file.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt() != 8 ||
            file.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt() != 3 ||
            file.GetFieldDefaulted(TiffTag.SAMPLEFORMAT)[0].ToInt() != 1 ||
            file.GetFieldDefaulted(TiffTag.PLANARCONFIG)[0].ToInt() != 1) return null;
        int rows = file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt();
        if (rows == -1 || rows > height) rows = height;
        if (rows <= 0) return null;
        var fields = ReadFields(source, file.CurrentDirOffset());
        uint[] offsets = ReadValues(source, fields, 273), counts = ReadValues(source, fields, 279);
        if (offsets.Length != (height + rows - 1) / rows || counts.Length != offsets.Length) return null;
        int predictor = checked((int)(ReadValues(source, fields, 317).FirstOrDefault(1u)));
        var result = new TiffPreviewCompatibility(source, offsets, counts, width, height, rows, predictor, photo == 2);
        int[] stored = Enumerable.Range(0, offsets.Length).Where(n => offsets[n] != 0 && counts[n] > 0).ToArray();
        if (stored.Length == 0) return result;
        // JPEG не является zlib: полные сохранённые полосы с сигнатурами SOI могут быть помечены как Deflate.
        if (stored.All(result.HasJpegSignature))
        {
            result.jpeg = true; return result;
        }
        if (photo == 6 && !fields.ContainsKey(530))
        {
            // TIFF6 требует vertical <= horizontal, оба значения из {1,2,4}. Не угадываем расположение данных.
            (int H, int V)[] candidates = [(1,1),(2,1),(2,2),(4,1),(4,2),(4,4)];
            foreach (int block in new[] { stored[0], stored[^1] }.Distinct())
            {
                int actual = result.InflatedLength(block), lines = Math.Min(rows, height - block * rows);
                if (actual <= 0) return result;
                candidates = candidates.Where(pair => (long)((width + pair.H - 1) / pair.H) *
                    ((lines + pair.V - 1) / pair.V) * (pair.H * pair.V + 2) == actual).ToArray();
            }
            if (candidates is [{ } pair] && !file.SetField((TiffTag)530, pair.H, pair.V))
                throw new InvalidDataException("TIFF preview sampling normalization failed.");
        }
        return result;
    }

    internal bool DecodeJpegStrip(int block, int[] target, int lines, INativeRasterPixelDecoder? decoder)
    {
        if (!jpeg) return false;
        if (decoder is null || (long)width * lines * 4 > Limit) throw new UnsupportedDocumentFeaturesException();
        using var timing = TiffDiagnostics.Measure("ReadDecodeCombined");
        using var encoded = new MemoryStream(ReadBlock(block));
        var geometry = decoder.Inspect(encoded, "JPG");
        if (geometry.Width != width || geometry.Height != lines) throw new InvalidDataException("JPEG strip geometry does not match TIFF.");
        byte[] pixels = new byte[checked(width * lines * 4)]; decoder.Decode(encoded, "JPG", geometry, pixels, CancellationToken.None);
        for (int y = 0; y < lines; y++) for (int x = 0; x < width; x++)
        {
            int n = (y * width + x) * 4;
            target[(lines - 1 - y) * width + x] = unchecked((int)(0xff000000u | (uint)(pixels[n + 2] | pixels[n + 1] << 8 | pixels[n] << 16)));
        }
        return true;
    }

    internal bool RecoverShortRgbStrip(int block, int[] target, int lines)
    {
        if (!rgb || predictor is not (1 or 2) || (uint)block >= offsets.Length) return false;
        int stride = checked(width * 3), expected = checked(stride * lines);
        if (expected > Limit) return false;
        byte[] raw = new byte[expected]; int read;
        try { read = Inflate(block, raw); }
        catch (InvalidDataException) { return false; }
        if (read <= 0 || read >= expected || read % stride != 0) return false;
        if (predictor == 2)
            for (int start = 0; start < read; start += stride)
                for (int x = 3; x < stride; x++) raw[start + x] = unchecked((byte)(raw[start + x] + raw[start + x - 3]));
        Array.Fill(target, -1);
        for (int n = 0; n < read / 3; n++) target[n] = unchecked((int)(0xff000000u | (uint)(raw[n * 3] | raw[n * 3 + 1] << 8 | raw[n * 3 + 2] << 16)));
        // Буферы полос RGBA идут снизу вверх, включая короткую последнюю полосу.
        for (int y = 0; y < lines / 2; y++)
            for (int x = 0; x < width; x++) (target[y * width + x], target[(lines - 1 - y) * width + x]) = (target[(lines - 1 - y) * width + x], target[y * width + x]);
        return true;
    }

    private int InflatedLength(int block)
    {
        try
        {
            byte[] bytes = ReadBlock(block); using var encoded = new MemoryStream(bytes); using var zip = new ZLibStream(encoded, CompressionMode.Decompress);
            byte[] scratch = new byte[8192]; int total = 0, read; uint a = 1, b = 0;
            while ((read = zip.Read(scratch)) > 0)
            { total = checked(total + read); if (total > Limit) return -1; Adler(scratch.AsSpan(0, read), ref a, ref b); }
            VerifyZlib(bytes, a, b);
            return total;
        }
        catch (InvalidDataException) { return -1; }
    }
    private int Inflate(int block, byte[] target)
    {
        byte[] bytes = ReadBlock(block); using var encoded = new MemoryStream(bytes); using var zip = new ZLibStream(encoded, CompressionMode.Decompress);
        int total = 0, read;
        while (total < target.Length && (read = zip.Read(target, total, target.Length - total)) > 0) total += read;
        if (zip.ReadByte() != -1) throw new InvalidDataException("Oversized TIFF preview strip.");
        uint a = 1, b = 0; Adler(target.AsSpan(0, total), ref a, ref b); VerifyZlib(bytes, a, b);
        return total;
    }
    private static void Adler(ReadOnlySpan<byte> bytes, ref uint a, ref uint b)
    {
        while (!bytes.IsEmpty)
        {
            int count = Math.Min(5552, bytes.Length);
            foreach (byte value in bytes[..count]) { a += value; b += a; }
            a %= 65521; b %= 65521; bytes = bytes[count..];
        }
    }
    private static void VerifyZlib(byte[] bytes, uint a, uint b)
    {
        // ZLibStream может достичь конца ввода без ошибки отсутствующего окончания. Проверяем также фактические
        // оболочку и контрольную сумму: обрезанный поток не должен считаться успешно восстановленным.
        if (bytes.Length < 6 || (bytes[0] & 15) != 8 || (bytes[0] >> 4) > 7 ||
            ((bytes[0] << 8) | bytes[1]) % 31 != 0 || (bytes[1] & 32) != 0 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(bytes.Length - 4)) != (b << 16 | a))
            throw new InvalidDataException("Invalid TIFF zlib preview checksum.");
    }
    private bool HasJpegSignature(int block)
    {
        if (counts[block] < 2 || offsets[block] > source.Length - counts[block]) return false;
        source.Position = offsets[block]; return source.ReadByte() == 255 && source.ReadByte() == 216;
    }
    private byte[] ReadBlock(int block)
    {
        if (counts[block] is 0 or > Limit || offsets[block] == 0 || offsets[block] > source.Length - counts[block])
            throw new InvalidDataException("Invalid TIFF preview strip bounds.");
        byte[] bytes = new byte[checked((int)counts[block])]; source.Position = offsets[block]; source.ReadExactly(bytes); return bytes;
    }
    private sealed record Field(int Type, uint Count, uint Value, long Inline, bool Little);
    private static Dictionary<int, Field> ReadFields(Stream source, long directory)
    {
        byte[] header = new byte[8]; source.Position = 0; source.ReadExactly(header);
        bool little = header[0] == 'I' && header[1] == 'I';
        if (!little && !(header[0] == 'M' && header[1] == 'M')) throw new InvalidDataException();
        source.Position = directory; Span<byte> entry = stackalloc byte[12]; source.ReadExactly(entry[..2]);
        int count = U16(entry, little); var fields = new Dictionary<int, Field>();
        if (directory < 8 || directory > source.Length - 2 - count * 12L - 4) throw new InvalidDataException();
        for (int n = 0; n < count; n++)
        {
            source.ReadExactly(entry); int tag = U16(entry, little);
            if (tag is 273 or 279 or 317 or 530)
                if (!fields.TryAdd(tag, new(U16(entry[2..], little), U32(entry[4..], little), U32(entry[8..], little), directory + 2 + n * 12L + 8, little))) throw new InvalidDataException();
        }
        return fields;
    }
    private static uint[] ReadValues(Stream source, Dictionary<int, Field> fields, int tag)
    {
        if (!fields.TryGetValue(tag, out var field)) return [];
        if (field.Type is not (3 or 4) || field.Count > 200000) throw new InvalidDataException();
        int width = field.Type == 3 ? 2 : 4, size = checked((int)field.Count * width);
        long position = size <= 4 ? field.Inline : field.Value;
        if (position < 0 || position > source.Length - size) throw new InvalidDataException();
        byte[] bytes = new byte[size]; source.Position = position; source.ReadExactly(bytes);
        return Enumerable.Range(0, checked((int)field.Count)).Select(n => width == 2 ? U16(bytes.AsSpan(n * width), field.Little) : U32(bytes.AsSpan(n * width), field.Little)).ToArray();
    }
    private static ushort U16(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    private static uint U32(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
}
