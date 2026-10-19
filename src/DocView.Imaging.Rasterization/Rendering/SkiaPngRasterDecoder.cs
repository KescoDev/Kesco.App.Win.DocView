using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Механизм пикселей PNG изолированного рабочего процесса; правила контейнера, плотности и ключа остаются в декодере штампов.</summary>
/// <remarks>Pins borrowed input only through codec disposal and transfers one managed unpremultiplied BGRA buffer.
/// No streams, source clone, UI, color conversion or implicit orientation. The caller's process job/deadline
/// bounds a native decode that cannot be interrupted cooperatively; cancellation is observed around the call.</remarks>
public sealed class SkiaPngRasterDecoder : IPngRasterDecoder
{
    /// <inheritdoc/>
    public unsafe AnnotationRasterImage Decode(ReadOnlyMemory<byte> encoded, int width, int height, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (encoded.Length is < 1 or > StampBitmapProtocol.MaximumEncodedBytes ||
            width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension ||
            (long)width * height > PageProtocol.MaxPixels) throw new NotSupportedException("Unsupported stamp dimensions.");
        using var pin = encoded.Pin();
        using var data = SKData.Create((IntPtr)pin.Pointer, encoded.Length);
        using var codec = SKCodec.Create(data) ?? throw new NotSupportedException("Unsupported stamp encoding.");
        if (codec.EncodedFormat != SKEncodedImageFormat.Png || codec.Info.Width != width || codec.Info.Height != height ||
            codec.FrameCount > 1 || codec.EncodedOrigin != SKEncodedOrigin.TopLeft)
            throw new NotSupportedException("Unsupported stamp encoding.");
        byte[] pixels = new byte[checked(width * height * 4)];
        // Null в целевом цветовом пространстве сохраняет разрешённые значения отсчётов sRGB без преобразования профиля и предварительного умножения.
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        if (codec.GetPixels(info, pixels) != SKCodecResult.Success) throw new InvalidDataException("Incomplete stamp decode.");
        token.ThrowIfCancellationRequested();
        return new(width, height, pixels);
    }
}
