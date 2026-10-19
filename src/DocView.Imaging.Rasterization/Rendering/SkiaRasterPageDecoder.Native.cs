using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Декодирование непрозрачных JPEG/PNG8 в исходном размере для TIFF и монохромной обработки без масштабирования просмотра и преобразования цветового пространства.</summary>
public sealed partial class SkiaRasterPageDecoder
{
    /// <inheritdoc/>
    public RasterEncodedPage Inspect(Stream source, string expectedFormat)
    {
        ValidateStream(source, expectedFormat); source.Position = 0;
        using var stream = new SKManagedStream(source, disposeManagedStream: false);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Raster codec unavailable.");
        return Inspect(codec, expectedFormat);
    }

    /// <inheritdoc/>
    public unsafe void Decode(Stream source, string expectedFormat, RasterEncodedPage expected, Memory<byte> target, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); expected.Validate(); ValidateStream(source, expectedFormat);
        if (target.Length != checked(expected.Width * expected.Height * 4))
            throw new NotSupportedException("Unsupported native raster decode admission.");
        token.ThrowIfCancellationRequested(); source.Position = 0;
        using var stream = new SKManagedStream(source, disposeManagedStream: false);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Raster codec unavailable.");
        if (Inspect(codec, expectedFormat) != expected || codec.Info.AlphaType != SKAlphaType.Opaque)
            throw new InvalidDataException("Native raster geometry or opacity changed.");
        // Пустое цветовое пространство назначения сохраняет допущенные значения отсчётов устройства без преобразования профиля.
        var info = new SKImageInfo(expected.Width, expected.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pin = target.Pin();
        if (codec.GetPixels(info, (IntPtr)pin.Pointer) != SKCodecResult.Success)
            throw new InvalidDataException("Incomplete native raster decode.");
        token.ThrowIfCancellationRequested();
    }

    private static void ValidateStream(Stream source, string format)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek || source.Length <= 0 || source.Length > NativeRasterDecodeLimits.MaximumEncodedBytes(format))
            throw new NotSupportedException("Unsupported native raster stream.");
    }
}
