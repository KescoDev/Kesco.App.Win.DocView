using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общий допуск цвета и точности закодированного JPEG до декодирования TIFF и точного встраивания PDF.</summary>
/// <remarks>Borrows the owner's sealed file guard, scans bounded marker/entropy metadata, retains no compressed-file array.
/// ICC, Adobe/MPO and calibrated color remain explicit unsupported; no PDFium initialization is required.</remarks>
internal static class NativeJpegColorAdmission
{
    /// <summary>Принимает только восьмибитный обычный и прогрессивный серый или RGB JPEG без профилей и неоднозначных цветовых правил Adobe/MPO.</summary>
    internal static void Validate(FileStream source, NativeRasterPage expected, CancellationToken token)
    {
        if (source.Length is <= 0 or > PdfJpegSource.MaximumEncodedBytes) throw new UnsupportedDocumentFeaturesException();
        source.Position = 0;
        if (source.ReadByte() != 255 || source.ReadByte() != 216) throw new FileMetadataMismatchException();
        Span<byte> length = stackalloc byte[2]; bool frameSeen = false, scanSeen = false, entropy = false;
        for (int segment = 0; segment < 4096; segment++)
        {
            token.ThrowIfCancellationRequested();
            int marker = NextMarker(source, entropy, token); entropy = false;
            if (marker == 217)
            {
                if (!frameSeen || !scanSeen || source.Position != source.Length) throw new UnsupportedDocumentFeaturesException();
                return;
            }
            if (marker is < 0 or 0 or 216 || marker is >= 208 and <= 215) throw new InvalidDataException("Invalid JPEG marker.");
            if (marker == 1) continue;
            source.ReadExactly(length); int count = BinaryPrimitives.ReadUInt16BigEndian(length) - 2;
            if (count < 0 || count > source.Length - source.Position) throw new InvalidDataException("Invalid JPEG segment length.");
            if (marker == 218)
            {
                if (!frameSeen || count < 6) throw new InvalidDataException("Invalid JPEG scan header.");
                source.Seek(count, SeekOrigin.Current); scanSeen = true; entropy = true;
            }
            else if (marker is >= 192 and <= 207 && marker is not (196 or 200 or 204))
            {
                byte[] frame = new byte[count]; source.ReadExactly(frame);
                if (frameSeen || marker is not (192 or 194) || count < 6 || frame[0] != 8 || frame[5] is not (1 or 3) || count != 6 + 3 * frame[5] ||
                    BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(1)) != expected.RawHeight ||
                    BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(3)) != expected.RawWidth) throw new UnsupportedDocumentFeaturesException();
                frameSeen = true;
            }
            else if (marker is 225 or 226 or 238)
            {
                byte[] data = new byte[count]; source.ReadExactly(data);
                if (marker == 238 || data.AsSpan().StartsWith("ICC_PROFILE\0"u8) || data.AsSpan().StartsWith("MPF\0"u8))
                    throw new UnsupportedDocumentFeaturesException();
                if (marker == 225 && data.AsSpan().StartsWith("Exif\0\0"u8)) AdmitExifColor(data.AsSpan(6));
            }
            else source.Seek(count, SeekOrigin.Current);
        }
        throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Отклоняет калиброванный, Adobe и некалиброванный EXIF-цвет, недоступный контракту простого PDF и TIFF без профиля.</summary>
    /// <remarks>Only bounded IFD0/ExifIFD color facts are read. An absent color declaration remains ordinary
    /// unprofiled device color; this never treats a non-sRGB declaration as equivalent to sRGB.</remarks>
    private static void AdmitExifColor(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8) throw new InvalidDataException("Truncated EXIF color metadata.");
        bool little = data[..2].SequenceEqual("II"u8);
        if (!little && !data[..2].SequenceEqual("MM"u8) || Read16(data[2..], little) != 42) throw new UnsupportedDocumentFeaturesException();
        uint first = Read32(data[4..], little), exif = 0;
        for (int directory = 0; directory < 2; directory++)
        {
            uint position = directory == 0 ? first : exif; if (position == 0 && directory == 1) return;
            if (position < 8 || position > data.Length - 2) throw new InvalidDataException("Invalid EXIF color directory.");
            int offset = (int)position, count = Read16(data[offset..], little);
            if (count > 4096 || (long)offset + 2 + count * 12L + 4 > data.Length) throw new InvalidDataException("Invalid EXIF color directory.");
            bool colorSeen = false;
            for (int index = 0; index < count; index++)
            {
                var entry = data.Slice(offset + 2 + 12 * index, 12); int tag = Read16(entry, little);
                if (tag is 0x12D or 0x13E or 0x13F or 0x8773) throw new UnsupportedDocumentFeaturesException();
                if (directory == 0 && tag == 0x8769)
                {
                    if (exif != 0 || Read16(entry[2..], little) != 4 || Read32(entry[4..], little) != 1) throw new InvalidDataException("Invalid EXIF subdirectory.");
                    exif = Read32(entry[8..], little); if (exif == 0) throw new InvalidDataException("Missing EXIF subdirectory.");
                }
                if (directory == 1 && tag == 0xA001)
                {
                    if (colorSeen || Read16(entry[2..], little) != 3 || Read32(entry[4..], little) != 1 || Read16(entry[8..], little) != 1)
                        throw new UnsupportedDocumentFeaturesException();
                    colorSeen = true;
                }
            }
        }
    }
    private static ushort Read16(ReadOnlySpan<byte> data, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
    private static uint Read32(ReadOnlySpan<byte> data, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);

    /// <summary>Пропускает байты кодирования и маркеры перезапуска, проверяя метаданные между прогрессивными проходами и перед первым проходом.</summary>
    /// <remarks>FileStream buffers reads; no compressed-file array is retained. Cancellation is sampled every
    /// 64 KiB of entropy, and the parent's deadline remains authoritative. Only the 16 MiB admission uses this scan.</remarks>
    private static int NextMarker(FileStream source, bool entropy, CancellationToken token)
    {
        int read = 0;
        while (true)
        {
            int value = source.ReadByte();
            if ((++read & 65535) == 0) token.ThrowIfCancellationRequested();
            if (value < 0) throw new EndOfStreamException();
            if (value != 255)
            {
                if (!entropy) throw new InvalidDataException("Invalid JPEG marker.");
                continue;
            }
            int fills = 0;
            do { value = source.ReadByte(); if (++fills > 4096) throw new UnsupportedDocumentFeaturesException(); } while (value == 255);
            if (value < 0) throw new EndOfStreamException();
            if (entropy && (value == 0 || value is >= 208 and <= 215)) continue;
            return value;
        }
    }

}
