using System.Buffers.Binary;
using System.IO.Hashing;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Потоковый допуск непрозрачного контейнера PNG8 и цвета для вывода TIFF средствами формата и монохромного преобразования до изменения размера.</summary>
/// <remarks>Borrows the sealed source, validates all chunk CRCs without keeping IDAT/text contents, and never
/// decodes pixels. PNG transparency/profile/precision/animation features outside the current native contract
/// fail before output creation. Actual sample decoding remains the isolated Skia adapter; original bytes stay intact.</remarks>
internal static class NativePngColorAdmission
{
    internal const long MaximumEncodedBytes = NativeRasterDecodeLimits.MaximumPngBytes;
    internal const long MaximumIncludedBytes = 256 * 1024 * 1024;
    private const uint Ihdr = 0x49484452, Idat = 0x49444154, Iend = 0x49454e44, Plte = 0x504c5445;

    /// <summary>Перепроверяет зафиксированную однокадровую геометрию и целостность блоков каждого байта при ограниченной работе разбора.</summary>
    internal static RasterEncodedPage Inspect(FileStream source, CancellationToken token)
    {
        if (source.Length is < 33 or > MaximumEncodedBytes) throw new UnsupportedDocumentFeaturesException();
        source.Position = 0; Span<byte> signature = stackalloc byte[8]; source.ReadExactly(signature);
        ReadOnlySpan<byte> magic = [137, 80, 78, 71, 13, 10, 26, 10];
        if (!signature.SequenceEqual(magic)) throw new FileMetadataMismatchException();
        byte[] buffer = new byte[128 * 1024]; var crc = new Crc32(); var singletons = new HashSet<uint>();
        Span<byte> header = stackalloc byte[8], checksum = stackalloc byte[4], prefix = stackalloc byte[32];
        bool data = false, dataEnded = false, palette = false; byte color = 255; long dataBytes = 0, metadata = 0;
        RasterEncodedPage? geometry = null;
        for (int chunk = 0; chunk < 4096; chunk++)
        {
            token.ThrowIfCancellationRequested();
            if (source.Position > source.Length - 12) throw new InvalidDataException("Truncated PNG chunk.");
            source.ReadExactly(header); uint count = Big(header), type = Big(header[4..]);
            if (count > source.Length - source.Position - 4 || (chunk == 0) != (type == Ihdr))
                throw new InvalidDataException("Invalid PNG chunk length/order.");
            for (int index = 4; index < 8; index++)
                if (header[index] is not (>= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z'))
                    throw new InvalidDataException("Invalid PNG chunk name.");
            if (header[6] is >= (byte)'a' and <= (byte)'z') throw new UnsupportedDocumentFeaturesException();
            if (type != Idat && (metadata += count) > 1024 * 1024) throw new UnsupportedDocumentFeaturesException();
            if (type is not (Idat or 0x74455874 or 0x7a545874 or 0x69545874) && !singletons.Add(type))
                throw new InvalidDataException("Duplicate PNG native metadata.");
            if (type != Idat && data) dataEnded = true;
            crc.Reset(); crc.Append(header[4..]); prefix.Clear(); int consumed = 0;
            while (consumed < count)
            {
                token.ThrowIfCancellationRequested(); int bytes = (int)Math.Min(buffer.Length, count - consumed);
                source.ReadExactly(buffer.AsSpan(0, bytes)); crc.Append(buffer.AsSpan(0, bytes));
                if (consumed < prefix.Length) buffer.AsSpan(0, Math.Min(bytes, prefix.Length - consumed)).CopyTo(prefix[consumed..]);
                consumed += bytes;
            }
            source.ReadExactly(checksum);
            if (crc.GetCurrentHashAsUInt32() != Big(checksum)) throw new InvalidDataException("PNG native chunk CRC differs.");
            switch (type)
            {
                case Ihdr:
                    if (count != 13 || Big(prefix) is < 1 or > 200000 || Big(prefix[4..]) is < 1 or > 200000 ||
                        prefix[8] != 8 || prefix[9] is not (0 or 2) || prefix[10] != 0 || prefix[11] != 0 || prefix[12] > 1)
                        throw new UnsupportedDocumentFeaturesException();
                    geometry = new((int)Big(prefix), (int)Big(prefix[4..]), 1); geometry.Validate(); color = prefix[9]; break;
                case Plte:
                    if (data || color != 2 || count is < 3 or > 768 || count % 3 != 0) throw new UnsupportedDocumentFeaturesException();
                    palette = true; break;
                case Idat:
                    if (dataEnded) throw new InvalidDataException("Noncontiguous PNG image chunks.");
                    data = true; dataBytes += count; break;
                case Iend:
                    if (!data || dataBytes == 0 || count != 0 || source.Position != source.Length) throw new InvalidDataException("Invalid PNG native EOF.");
                    return geometry ?? throw new InvalidDataException("Missing PNG native geometry.");
                case 0x70485973: // pHYs; фактическая плотность читается отдельно под той же защитой.
                    if (data || count != 9 || prefix[8] > 1) throw new UnsupportedDocumentFeaturesException();
                    // Неравное безразмерное соотношение сторон непредставимо в текущих собственных данных; не отбрасываем его как неизвестное DPI.
                    if (prefix[8] == 0 && Big(prefix) != Big(prefix[4..])) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x73524742: // sRGB
                    if (data || palette || count != 1 || prefix[0] > 3) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x67414d41: // Каноническое gAMA.
                    if (data || palette || count != 4 || Big(prefix) != 45455) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x6348524d: // Каноническое cHRM для sRGB.
                    ReadOnlySpan<uint> srgb = [31270, 32900, 64000, 33000, 30000, 60000, 15000, 6000];
                    if (data || palette || count != 32) throw new UnsupportedDocumentFeaturesException();
                    for (int index = 0; index < srgb.Length; index++)
                        if (Big(prefix[(index * 4)..]) != srgb[index]) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x74455874: // tEXt
                case 0x7a545874: // zTXt
                case 0x69545874: // iTXt; метаданные не исполняются, не распаковываются, содержимое не журналируется.
                    break;
                case 0x74494d45: // tIME
                    if (count != 7) throw new InvalidDataException("Invalid PNG native timestamp.");
                    break;
                default:
                    throw new UnsupportedDocumentFeaturesException();
            }
        }
        throw new UnsupportedDocumentFeaturesException();
    }

    private static uint Big(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32BigEndian(bytes);
}
