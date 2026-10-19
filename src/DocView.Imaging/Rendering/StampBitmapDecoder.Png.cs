using System.Buffers.Binary;
using System.IO.Hashing;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

public static partial class StampBitmapDecoder
{
    private static ReadOnlySpan<byte> PngSignature => [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>Проверяет плотность и ограниченную полную структуру PNG до системной работы; применяет прежний цветовой ключ на месте.</summary>
    /// <remarks>Only canonical sRGB metadata is admitted in this initial capability. Text/time metadata is inert;
    /// EXIF, animation, unknown metadata and alternate color descriptions fail rather than silently change appearance.
    /// CRC32 is only a format check. It does not grant trust or replace source revision/authorization checks.</remarks>
    private static StampBitmap DecodePng(ReadOnlyMemory<byte> encoded, bool internalMark, IPngRasterDecoder decoder,
        CancellationToken token)
    {
        var bytes = encoded.Span;
        int offset = 8, chunks = 0, width = 0, height = 0, depth = 0, color = 0, paletteEntries = 0;
        uint horizontal = 0, vertical = 0;
        bool data = false, dataEnded = false, finished = false;
        var seen = new HashSet<uint>();
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            if (++chunks > 4096 || bytes.Length - offset < 12) throw new UnsupportedDocumentFeaturesException();
            uint size = Big(bytes, offset), kind = Big(bytes, offset + 4);
            if (size > bytes.Length - offset - 12) throw new UnsupportedDocumentFeaturesException();
            int length = (int)size;
            var payload = bytes.Slice(offset + 8, length);
            if (Crc32.HashToUInt32(bytes.Slice(offset + 4, length + 4)) != Big(bytes, offset + 8 + length) ||
                (chunks == 1 && kind != 0x49484452)) throw new UnsupportedDocumentFeaturesException();
            if (data && kind != 0x49444154) dataEnded = true;
            // Структурные блоки и блоки оформления уникальны; повторяться могут только данные и неисполняемые текстовые блоки.
            if (kind is not (0x49444154 or 0x74455874 or 0x7A545874 or 0x69545874) && !seen.Add(kind))
                throw new UnsupportedDocumentFeaturesException();
            switch (kind)
            {
                case 0x49484452: // IHDR
                    if (chunks != 1 || length != 13) throw new UnsupportedDocumentFeaturesException();
                    uint w = Big(payload, 0), h = Big(payload, 4);
                    if (w is 0 or > PageProtocol.MaxDimension || h is 0 or > PageProtocol.MaxDimension ||
                        (long)w * h > PageProtocol.MaxPixels) throw new UnsupportedDocumentFeaturesException();
                    width = (int)w; height = (int)h; depth = payload[8]; color = payload[9];
                    bool samples = color switch { 0 or 3 => depth is 1 or 2 or 4 or 8, 2 or 4 or 6 => depth == 8, _ => false };
                    if (!samples || payload[10] != 0 || payload[11] != 0 || payload[12] > 1)
                        throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x504C5445: // PLTE
                    if (data || seen.Contains(0x74524E53) || color is 0 or 4 || length is < 3 or > 768 || length % 3 != 0)
                        throw new UnsupportedDocumentFeaturesException();
                    paletteEntries = length / 3;
                    if (color == 3 && paletteEntries > 1 << depth) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x74524E53: // tRNS
                    if (data || !(color switch
                    {
                        0 => length == 2 && BinaryPrimitives.ReadUInt16BigEndian(payload) < 1 << depth,
                        2 => length == 6 && payload[0] == 0 && payload[2] == 0 && payload[4] == 0,
                        3 => paletteEntries > 0 && length > 0 && length <= paletteEntries,
                        _ => false
                    }))
                        throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x70485973: // pHYs: единицы должны быть метрами, а не предполагаемой плотностью экрана.
                    if (data || length != 9 || payload[8] != 1) throw new UnsupportedDocumentFeaturesException();
                    horizontal = Big(payload, 0); vertical = Big(payload, 4);
                    if (horizontal == 0 || vertical == 0) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x73524742: // sRGB
                    if (data || paletteEntries > 0 || length != 1 || payload[0] > 3) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x67414D41: // gAMA
                    if (data || paletteEntries > 0 || length != 4 || Big(payload, 0) != 45455)
                        throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x6348524D: // cHRM: канонические основные цвета sRGB и точка белого.
                    ReadOnlySpan<uint> srgb = [31270, 32900, 64000, 33000, 30000, 60000, 15000, 6000];
                    if (data || paletteEntries > 0 || length != 32) throw new UnsupportedDocumentFeaturesException();
                    for (int i = 0; i < srgb.Length; i++)
                        if (Big(payload, i * 4) != srgb[i]) throw new UnsupportedDocumentFeaturesException();
                    break;
                case 0x49444154: // IDAT
                    if (dataEnded || color == 3 && paletteEntries == 0) throw new UnsupportedDocumentFeaturesException();
                    data = true;
                    break;
                case 0x49454E44: // IEND
                    if (!data || length != 0 || offset + 12 != bytes.Length) throw new UnsupportedDocumentFeaturesException();
                    finished = true;
                    break;
                case 0x74455874: // tEXt
                case 0x7A545874: // zTXt
                case 0x69545874: // iTXt
                case 0x74494D45: // tIME
                    break;
                default:
                    throw new UnsupportedDocumentFeaturesException();
            }
            offset += length + 12;
        }
        if (!finished || horizontal == 0 || vertical == 0) throw new UnsupportedDocumentFeaturesException();
        var image = decoder.Decode(encoded, width, height, token);
        if (image.Width != width || image.Height != height || image.Pixels.Length != checked(width * height * 4))
            throw new InvalidDataException("Invalid stamp pixel geometry.");
        var pixels = image.Pixels;
        int keyOffset = (height - 1) * width * 4;
        uint key = internalMark ? 0xFFFFFFu : PixelRgb(pixels, keyOffset);
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = y * width * 4, end = x + width * 4; x < end; x += 4)
                if (PixelRgb(pixels, x) == key) pixels[x + 3] = 0;
        }
        return new(image, horizontal * 0.0254, vertical * 0.0254);
    }

    private static uint Big(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
    private static uint PixelRgb(byte[] bytes, int offset) => (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16);
}
