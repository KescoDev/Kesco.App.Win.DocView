using System.Buffers.Binary;
using System.IO.Hashing;

namespace DocView.Imaging;

/// <summary>Ограниченная проверка физической плотности неизменных локальных растров без декодирования пикселей и выдуманного DPI.</summary>
/// <remarks>Called by source preparation before publishing normalized page geometry. Borrows a seekable stream,
/// seeks over compressed data and limits metadata counts/allocations. EXIF IFD0 density takes precedence as a
/// pair, not per-axis fallback; sub-IFDs/embedded thumbnails and unknown metadata remain untouched in the file.</remarks>
internal static class RasterDensityReader
{
    private const int MaximumMetadataBytes = 1024 * 1024;

    internal static (double? X, double? Y) Read(Stream source, string format)
    {
        source.Position = 0;
        return format switch { "JPG" => Jpeg(source), "PNG" => Png(source), "BMP" => Bmp(source), _ => throw new NotSupportedException() };
    }

    private static (double?, double?) Bmp(Stream source)
    {
        Span<byte> header = stackalloc byte[54]; source.ReadExactly(header[..18]);
        uint dib = BinaryPrimitives.ReadUInt32LittleEndian(header[14..]);
        if (dib == 12) return (null, null); // Базовый заголовок OS/2 не содержит полей плотности.
        if (dib < 40 || dib > MaximumMetadataBytes) throw new NotSupportedException("Unsupported BMP header.");
        source.ReadExactly(header[18..]);
        int x = BinaryPrimitives.ReadInt32LittleEndian(header[38..]), y = BinaryPrimitives.ReadInt32LittleEndian(header[42..]);
        if (x < 0 || y < 0) throw new InvalidDataException("Invalid BMP density.");
        return (x == 0 ? null : x * 0.0254, y == 0 ? null : y * 0.0254);
    }

    /// <summary>Обходит ограниченные сегменты маркеров перед сканированием; EXIF читает не более одних данных APP1, а не пиксели JPEG.</summary>
    private static (double?, double?) Jpeg(Stream source)
    {
        if (source.ReadByte() != 255 || source.ReadByte() != 216) throw new InvalidDataException("Invalid JPEG header.");
        (double?, double?) fallback = (null, null); (double?, double?)? exif = null;
        bool jfifSeen = false, exifSeen = false; long inspected = 0;
        Span<byte> size = stackalloc byte[2];
        for (int segment = 0; segment < 4096; segment++)
        {
            if (source.ReadByte() != 255) throw new InvalidDataException("Invalid JPEG marker.");
            int marker, fills = 0;
            do { marker = source.ReadByte(); if (++fills > 4096) throw new NotSupportedException("JPEG marker limit."); } while (marker == 255);
            if (marker < 0 || marker is 0 or 216 || marker is >= 208 and <= 215) throw new InvalidDataException("Invalid JPEG marker.");
            if (marker is 218 or 217) return exif ?? fallback;
            if (marker == 1) continue;
            source.ReadExactly(size); int bytes = BinaryPrimitives.ReadUInt16BigEndian(size) - 2;
            if (bytes < 0 || bytes > source.Length - source.Position) throw new InvalidDataException("Invalid JPEG segment length.");
            inspected += bytes;
            if (inspected > 16 * MaximumMetadataBytes) throw new NotSupportedException("JPEG metadata budget exceeded.");
            if (marker is 224 or 225)
            {
                byte[] data = new byte[bytes]; source.ReadExactly(data);
                if (marker == 224 && data.AsSpan().StartsWith("JFIF\0"u8))
                {
                    if (jfifSeen || data.Length < 14) throw new InvalidDataException("Invalid JFIF density header.");
                    jfifSeen = true; int unit = data[7];
                    int x = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(8)), y = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(10));
                    if (unit > 2) throw new InvalidDataException("Invalid JFIF unit.");
                    fallback = (unit == 0 || x == 0 ? null : unit == 2 ? x * 2.54 : x,
                        unit == 0 || y == 0 ? null : unit == 2 ? y * 2.54 : y);
                }
                if (marker == 225 && data.AsSpan().StartsWith("Exif\0\0"u8))
                {
                    if (exifSeen) throw new NotSupportedException("Multiple EXIF density headers.");
                    exifSeen = true; exif = Exif(data.AsSpan(6));
                }
            }
            else source.Seek(bytes, SeekOrigin.Current);
        }
        throw new NotSupportedException("JPEG segment budget exceeded.");
    }

    /// <summary>Читает pHYs и eXIf с проверкой CRC; сжатые данные IDAT пропускает без удержания.</summary>
    private static (double?, double?) Png(Stream source)
    {
        source.Position = 8; Span<byte> header = stackalloc byte[8]; Span<byte> crc = stackalloc byte[4];
        (double?, double?) fallback = (null, null); (double?, double?)? exif = null;
        bool physSeen = false, exifSeen = false, dataSeen = false;
        for (int chunk = 0; chunk < 4096; chunk++)
        {
            source.ReadExactly(header); uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
            if ((long)length + 4 > source.Length - source.Position) throw new InvalidDataException("Invalid PNG chunk length.");
            var type = header[4..];
            if (type.SequenceEqual("acTL"u8)) throw new NotSupportedException("Animated PNG is not a single-page import.");
            bool physical = type.SequenceEqual("pHYs"u8), isExif = type.SequenceEqual("eXIf"u8);
            if (physical || isExif)
            {
                if (length > MaximumMetadataBytes || physical && (length != 9 || physSeen || dataSeen) || isExif && exifSeen)
                    throw new NotSupportedException("Unsupported PNG density metadata.");
                byte[] data = new byte[checked((int)length + 4)]; type.CopyTo(data); source.ReadExactly(data.AsSpan(4)); source.ReadExactly(crc);
                if (Crc32.HashToUInt32(data) != BinaryPrimitives.ReadUInt32BigEndian(crc)) throw new InvalidDataException("PNG metadata CRC mismatch.");
                if (physical)
                {
                    physSeen = true; uint x = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4)), y = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8));
                    int unit = data[12]; if (unit > 1) throw new InvalidDataException("Invalid PNG density unit.");
                    fallback = (unit == 0 || x == 0 ? null : x * 0.0254, unit == 0 || y == 0 ? null : y * 0.0254);
                }
                else { exifSeen = true; exif = Exif(data.AsSpan(4)); }
            }
            else source.Seek((long)length + 4, SeekOrigin.Current);
            if (type.SequenceEqual("IDAT"u8)) dataSeen = true;
            if (type.SequenceEqual("IEND"u8))
            {
                if (length != 0 || !dataSeen || source.Position != source.Length) throw new InvalidDataException("Invalid PNG end.");
                return exif ?? fallback;
            }
        }
        throw new NotSupportedException("PNG chunk budget exceeded.");
    }

    /// <summary>Читает только теги плотности IFD0 из уже ограниченных EXIF-данных формата TIFF, проверяя каждый ссылочный диапазон.</summary>
    private static (double?, double?)? Exif(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8) throw new InvalidDataException("Truncated EXIF header.");
        bool little = data[0] == 'I' && data[1] == 'I';
        if (!little && !(data[0] == 'M' && data[1] == 'M') || U16(data[2..], little) != 42) throw new NotSupportedException("Unsupported EXIF header.");
        uint offset = U32(data[4..], little);
        if (offset < 8 || offset > data.Length - 2) throw new InvalidDataException("Invalid EXIF IFD offset.");
        int start = (int)offset, count = U16(data[start..], little);
        if (count > 4096 || (long)start + 2 + count * 12L + 4 > data.Length) throw new InvalidDataException("Invalid EXIF directory.");
        double? x = null, y = null; int? unit = null; bool seenX = false, seenY = false;
        for (int index = 0; index < count; index++)
        {
            var entry = data.Slice(start + 2 + index * 12, 12); int tag = U16(entry, little);
            if (tag is not (282 or 283 or 296)) continue;
            int type = U16(entry[2..], little); uint values = U32(entry[4..], little);
            if (values != 1) throw new InvalidDataException("Invalid EXIF density count.");
            if (tag == 296)
            {
                if (type != 3 || unit is not null) throw new InvalidDataException("Invalid EXIF density unit.");
                unit = U16(entry[8..], little); if (unit is < 1 or > 3) throw new InvalidDataException("Invalid EXIF density unit.");
            }
            else
            {
                if (type != 5 || tag == 282 && seenX || tag == 283 && seenY) throw new InvalidDataException("Invalid EXIF density value.");
                uint position = U32(entry[8..], little);
                if (position > data.Length - 8) throw new InvalidDataException("Invalid EXIF density offset.");
                uint numerator = U32(data[(int)position..], little), denominator = U32(data[((int)position + 4)..], little);
                if (numerator == 0 || denominator == 0) throw new InvalidDataException("Invalid EXIF density rational.");
                if (tag == 282) { seenX = true; x = (double)numerator / denominator; } else { seenY = true; y = (double)numerator / denominator; }
            }
        }
        if (!seenX && !seenY && unit is null) return null;
        // Неизвестная единица намеренно не заменяется физическим разрешением процесса или платформы по умолчанию.
        return unit switch { 2 => (x, y), 3 => (x * 2.54, y * 2.54), _ => (null, null) };
    }
    private static ushort U16(ReadOnlySpan<byte> data, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
    private static uint U32(ReadOnlySpan<byte> data, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
}
