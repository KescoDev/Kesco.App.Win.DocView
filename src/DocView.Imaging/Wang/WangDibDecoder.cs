using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Ограниченный управляемый декодер самостоятельных изображений Wang OiDIB BITMAPINFOHEADER/BI_RGB.</summary>
/// <remarks>Used by the lazy annotation layer producer before Skia sees pixels. Borrows the tag payload;
/// returns one caller-owned top-down straight-alpha BGRA buffer, at most four million pixels. No Windows
/// bitmap parser, pointer/link following, palette inference, compression or color-profile fallback.
/// Legacy MakeTransparent uses the bottom-left pixel as a color key; BI_RGB reserved alpha is ignored.
/// Unsupported DIB variants remain original and cause explicit unsupported preview, never empty success.</remarks>
internal static class WangDibDecoder
{
    /// <summary>Проверяет все границы заголовка, палитры и шага строки до выделения памяти, затем преобразует ограниченный встроенный битмап.</summary>
    /// <param name="payload">Borrowed self-contained DIB bytes; no source copy or lifetime transfer.</param>
    /// <param name="token">Owning worker cancellation checked before allocation and per scanline.</param>
    /// <param name="transparentRgb">Optional explicit 24-bit RGB key for stamp artwork; null retains the original Wang bottom-left key.</param>
    internal static AnnotationRasterImage Decode(ReadOnlyMemory<byte> payload, CancellationToken token, uint? transparentRgb = null)
    {
        if (transparentRgb is > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(transparentRgb));
        var bytes = payload.Span; token.ThrowIfCancellationRequested();
        if (bytes.Length < 40) throw WangReadFailure.Refuse("WangDib", "TruncatedHeader", expected: 40, actual: bytes.Length);
        if (U32(bytes, 0) != 40) throw WangReadFailure.Refuse("WangDib", "HeaderVariantUnsupported", expected: 40, actual: U32(bytes, 0));
        if (U16(bytes, 12) != 1) throw WangReadFailure.Refuse("WangDib", "PlaneCountUnsupported", expected: 1, actual: U16(bytes, 12));
        if (U32(bytes, 16) != 0) throw new UnsupportedDocumentFeaturesException()
            { Diagnostic = new("WangDib", "CompressionUnsupported", Compression: U32(bytes, 16)) };
        int width = I32(bytes, 4), signedHeight = I32(bytes, 8); int bits = U16(bytes, 14);
        if (width is < 1 or > PageProtocol.MaxDimension || signedHeight is 0 or int.MinValue ||
            Math.Abs(signedHeight) > PageProtocol.MaxDimension || bits is not (1 or 4 or 8 or 16 or 24 or 32))
            throw new UnsupportedDocumentFeaturesException()
                { Diagnostic = new("WangDib", "DimensionsOrBitDepthUnsupported", Expected: PageProtocol.MaxDimension,
                    Actual: width, BitsPerSample: bits) };
        int height = Math.Abs(signedHeight);
        if ((long)width * height > PageProtocol.MaxPixels) throw WangReadFailure.Refuse("WangDib", "PixelBudgetExceeded",
            expected: PageProtocol.MaxPixels, actual: (long)width * height);
        uint used = U32(bytes, 32); int paletteCount;
        if (bits <= 8)
        {
            uint maximum = 1u << bits;
            if (used > maximum) throw WangReadFailure.Refuse("WangDib", "PaletteCountOutOfBounds", expected: maximum, actual: used);
            paletteCount = (int)(used == 0 ? maximum : used);
        }
        else
        {
            if (used != 0) throw WangReadFailure.Refuse("WangDib", "TrueColorPaletteUnsupported", expected: 0, actual: used);
            paletteCount = 0;
        }
        int stride = checked((int)(((long)width * bits + 31) / 32 * 4)), start = checked(40 + paletteCount * 4);
        long rasterBytes = (long)stride * height; uint declared = U32(bytes, 20);
        if (start > bytes.Length || rasterBytes > bytes.Length - start || declared != 0 &&
            (declared < rasterBytes || declared > bytes.Length - start)) throw WangReadFailure.Refuse("WangDib", "RasterPayloadBoundsMismatch",
                expected: rasterBytes, actual: bytes.Length - start);
        var pixels = new byte[checked(width * height * 4)];
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = bytes.Slice(start + (signedHeight > 0 ? height - 1 - y : y) * stride, stride);
            for (int x = 0; x < width; x++)
            {
                int offset = (y * width + x) * 4;
                if (bits <= 8)
                {
                    int index = bits switch { 1 => (row[x >> 3] >> (7 - (x & 7))) & 1, 4 => (row[x >> 1] >> ((x & 1) == 0 ? 4 : 0)) & 15, _ => row[x] };
                    if (index >= paletteCount) throw new UnsupportedDocumentFeaturesException();
                    bytes.Slice(40 + index * 4, 3).CopyTo(pixels.AsSpan(offset, 3));
                }
                else if (bits == 16)
                {
                    ushort value = U16(row, x * 2);
                    pixels[offset] = Scale5(value & 31); pixels[offset + 1] = Scale5((value >> 5) & 31); pixels[offset + 2] = Scale5((value >> 10) & 31);
                }
                else row.Slice(x * (bits / 8), 3).CopyTo(pixels.AsSpan(offset, 3));
                pixels[offset + 3] = 255;
            }
        }
        int key = (height - 1) * width * 4; byte blue = pixels[key], green = pixels[key + 1], red = pixels[key + 2];
        if (transparentRgb is { } color) { blue = (byte)color; green = (byte)(color >> 8); red = (byte)(color >> 16); }
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                int offset = (y * width + x) * 4;
                if (pixels[offset] == blue && pixels[offset + 1] == green && pixels[offset + 2] == red) pixels[offset + 3] = 0;
            }
        }
        return new(width, height, pixels);
    }
    private static byte Scale5(int value) => (byte)((value << 3) | (value >> 2));
    private static int I32(ReadOnlySpan<byte> value, int offset) => BinaryPrimitives.ReadInt32LittleEndian(value[offset..]);
    private static uint U32(ReadOnlySpan<byte> value, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(value[offset..]);
    private static ushort U16(ReadOnlySpan<byte> value, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(value[offset..]);
}
