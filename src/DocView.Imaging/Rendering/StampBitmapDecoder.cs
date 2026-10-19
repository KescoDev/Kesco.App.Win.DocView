using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Ограниченный декодер штампов только рабочего процесса с сохранением записанной физической плотности и прежних правил цветового ключа.</summary>
/// <remarks>BMP uses the managed Wang sample decoder; admitted PNG delegates pixels to a worker-local backend.
/// No GDI, file/network IO, screen-DPI guess or source copy. Unsupported formats
/// fail before a misleading placement preview. Encoded memory is borrowed; caller owns the single returned BGRA
/// array. Parent job/deadline bounds process lifetime; cancellation is observed per decoded scanline.</remarks>
public static partial class StampBitmapDecoder
{
    /// <summary>Декодирует выбранное определение или постоянное оформление ДСП; вид подписи и полномочия остаются вне обработки изображений.</summary>
    public static StampBitmap Decode(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token,
        IPngRasterDecoder? pngDecoder = null)
    {
        token.ThrowIfCancellationRequested(); var bytes = encoded.Span;
        if (bytes.Length <= StampBitmapProtocol.MaximumEncodedBytes && bytes.StartsWith(PngSignature))
            return DecodePng(encoded, internalMark, pngDecoder ?? throw new UnsupportedDocumentFeaturesException(), token);
        if (bytes.Length is < 54 or > StampBitmapProtocol.MaximumEncodedBytes || bytes[0] != 'B' || bytes[1] != 'M' ||
            U32(bytes, 2) != bytes.Length || U32(bytes, 6) != 0 || U32(bytes, 14) != 40)
            throw new UnsupportedDocumentFeaturesException();
        var dib = bytes[14..]; int width = I32(dib, 4), signedHeight = I32(dib, 8), bits = U16(dib, 14);
        if (width is < 1 or > PageProtocol.MaxDimension || signedHeight is 0 or int.MinValue ||
            Math.Abs((long)signedHeight) > PageProtocol.MaxDimension || bits is not (1 or 4 or 8 or 16 or 24 or 32))
            throw new UnsupportedDocumentFeaturesException();
        uint used = U32(dib, 32); long palette = bits <= 8 ? used == 0 ? 1L << bits : used : 0;
        long start = 14 + 40 + palette * 4, stride = ((long)width * bits + 31) / 32 * 4;
        if (U32(bytes, 10) != start || start + stride * Math.Abs((long)signedHeight) != bytes.Length)
            throw new UnsupportedDocumentFeaturesException();
        int horizontal = I32(dib, 24), vertical = I32(dib, 28);
        if (horizontal <= 0 || vertical <= 0) throw new UnsupportedDocumentFeaturesException();
        // Обычный MakeTransparent в GDI использует RGB нижнего левого угла; GetDSP сначала явно выбирает белый.
        var image = WangDibDecoder.Decode(encoded[14..], token, internalMark ? 0xFFFFFFu : null);
        return new(image, horizontal * 0.0254, vertical * 0.0254);
    }
    private static uint U32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    private static int I32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
}
