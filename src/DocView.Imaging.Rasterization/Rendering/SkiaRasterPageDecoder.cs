using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Механизм отображения JPEG/PNG/BMP внутри рабочего процесса с потоковыми кодеками и одним ограниченным исходным растром.</summary>
/// <remarks>No WPF/GDI dependency or source rewrite. Owns file streams/codecs/color spaces/images/pins for one
/// synchronous call. Parent job/deadline bounds native allocations and cancellation; it must not run in a UI
/// process. JPEG may downsample in the codec; PNG/BMP can require a full admitted source raster (≤128 MB),
/// never claimed to be arbitrary-size streaming. Render returns only a white-backed sRGB preview.
/// The separate native decode port borrows admitted device-color samples/scratch without preview resampling.</remarks>
public sealed partial class SkiaRasterPageDecoder : IRasterPageDecoder, INativeRasterPixelDecoder
{
    private readonly SkiaPreviewRenderer? previewRenderer;
    /// <summary>Заимствует необязательный ускоритель отображения рабочего процесса; декодирование исходного вывода всегда остаётся на CPU.</summary>
    public SkiaRasterPageDecoder(SkiaPreviewRenderer? previewRenderer = null) { this.previewRenderer = previewRenderer; }
    /// <inheritdoc/>
    public RasterEncodedPage Inspect(string filePath, string expectedFormat)
    {
        using var stream = new SKFileStream(filePath);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Raster codec unavailable.");
        return Inspect(codec, expectedFormat);
    }

    /// <summary>Проверяет фактический кодек, единственный кадр и предел выделения памяти до выделения пикселей.</summary>
    private static RasterEncodedPage Inspect(SKCodec codec, string format)
    {
        bool matches = format switch
        {
            "JPG" => codec.EncodedFormat == SKEncodedImageFormat.Jpeg,
            "PNG" => codec.EncodedFormat == SKEncodedImageFormat.Png,
            "BMP" => codec.EncodedFormat == SKEncodedImageFormat.Bmp,
            _ => false
        };
        if (!matches || codec.FrameCount > 1) throw new NotSupportedException("Unsupported raster encoding or frame count.");
        var page = new RasterEncodedPage(codec.Info.Width, codec.Info.Height, (int)codec.EncodedOrigin); page.Validate(); return page;
    }

    /// <inheritdoc/>
    public PageFrame Render(PageRequest request)
    {
        PageProtocol.Validate(request);
        if (request.PageIndex != 0 || request.ExpectedPages > 1 || request.Color is not (NativePixelColor.Preserve or NativePixelColor.Color))
            throw new NotSupportedException("Unsupported raster page or color conversion.");
        string format = NativeSourceFormat.FromPath(request.FilePath) ?? throw new NotSupportedException("Unsupported raster extension.");
        using var stream = new SKFileStream(request.FilePath);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Raster codec unavailable.");
        var source = Inspect(codec, format);
        int width = source.Orientation >= 5 ? source.Height : source.Width, height = source.Orientation >= 5 ? source.Width : source.Height;
        var region = request.Region ?? new PageRenderRegion(0, 0, width, height);
        region.ValidateWithin(width, height, integralPixels: true);
        bool transpose = request.QuarterTurns % 2 != 0;
        var size = PageProtocol.Fit(transpose ? region.Height : region.Width, transpose ? region.Width : region.Height, request.MaxWidth, request.MaxHeight);
        double scale = Math.Min(1, Math.Max((transpose ? size.Height : size.Width) / region.Width, (transpose ? size.Width : size.Height) / region.Height));
        var decoded = codec.GetScaledDimensions((float)scale);
        if (decoded.Width <= 0 || decoded.Height <= 0 || decoded.Width > source.Width || decoded.Height > source.Height ||
            (long)decoded.Width * decoded.Height > RasterEncodedPage.MaximumPixels) throw new NotSupportedException("Unbounded raster decode dimensions.");
        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul, srgb);
        byte[] pixels = new byte[checked(decoded.Width * decoded.Height * 4)], output = new byte[checked(size.Width * size.Height * 4)];
        var inputPin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            if (codec.GetPixels(info, inputPin.AddrOfPinnedObject()) != SKCodecResult.Success)
                throw new InvalidDataException("Incomplete raster decode.");
            var outputPin = GCHandle.Alloc(output, GCHandleType.Pinned);
            try
            {
                using var pixmap = new SKPixmap(info, inputPin.AddrOfPinnedObject(), checked(decoded.Width * 4));
                using var image = SKImage.FromPixels(pixmap) ?? throw new NotSupportedException("Raster image unavailable.");
                // Исходные пиксели декодера → объявленная ориентация → выбранные обрезка и отражения → поворот пользователя → вписанная область просмотра.
                (double X, double Y) Map(double x, double y)
                {
                    x *= (double)source.Width / decoded.Width; y *= (double)source.Height / decoded.Height;
                    (x, y) = source.Orientation switch
                    {
                        2 => (source.Width - x, y),
                        3 => (source.Width - x, source.Height - y),
                        4 => (x, source.Height - y),
                        5 => (y, x),
                        6 => (source.Height - y, x),
                        7 => (source.Height - y, source.Width - x),
                        8 => (y, source.Width - x),
                        _ => (x, y)
                    };
                    x -= region.X; y -= region.Y;
                    if (region.FlipX) x = region.Width - x; if (region.FlipY) y = region.Height - y;
                    (x, y) = request.QuarterTurns switch
                    {
                        1 => (region.Height - y, x),
                        2 => (region.Width - x, region.Height - y),
                        3 => (y, region.Width - x),
                        _ => (x, y)
                    };
                    return (x * size.Width / (transpose ? region.Height : region.Width), y * size.Height / (transpose ? region.Width : region.Height));
                }
                var origin = Map(0, 0); var axisX = Map(1, 0); var axisY = Map(0, 1);
                void Draw(SKCanvas canvas)
                {
                    canvas.SetMatrix(new SKMatrix((float)(axisX.X - origin.X), (float)(axisY.X - origin.X), (float)origin.X,
                        (float)(axisX.Y - origin.Y), (float)(axisY.Y - origin.Y), (float)origin.Y, 0, 0, 1));
                    canvas.DrawImage(image, new SKRect(0, 0, decoded.Width, decoded.Height), new SKSamplingOptions(SKFilterMode.Linear));
                }
                var outputInfo = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque, srgb);
                if (previewRenderer is not null) previewRenderer.Draw(outputInfo, outputPin.AddrOfPinnedObject(), decoded.Width, decoded.Height, Draw);
                else
                {
                    using var surface = SKSurface.Create(outputInfo, outputPin.AddrOfPinnedObject(), checked(size.Width * 4)) ??
                        throw new NotSupportedException("Raster surface unavailable.");
                    surface.Canvas.Clear(SKColors.White); Draw(surface.Canvas); surface.Canvas.Flush();
                }
            }
            finally { outputPin.Free(); }
        }
        finally { inputPin.Free(); }
        return new(1, size.Width, size.Height, output, 0);
    }
}
