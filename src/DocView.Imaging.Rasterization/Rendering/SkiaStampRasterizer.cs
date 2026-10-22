using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Portable worker-only stamp compositor with no rotated/full-page intermediate allocation.</summary>
/// <remarks>Borrows the exclusive opaque destination and sequential straight-alpha source buffers. Pins and native
/// images/surface live only inside this synchronous call. Producer owns ordering and geometry; caller discards
/// partially drawn pixels on failure and owns process deadline/kill when a native call cannot observe cancellation.</remarks>
public sealed class SkiaStampRasterizer : IStampRasterizer
{
    /// <inheritdoc/>
    public void Draw(PageFrame frame, AnnotationRasterTransform pageToFrame, IEnumerable<StampRasterLayer> layers, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(frame); ArgumentNullException.ThrowIfNull(layers); pageToFrame.Validate();
        ValidatePixels(frame.Width, frame.Height, frame.Pixels); token.ThrowIfCancellationRequested();
        for (int offset = 3; offset < frame.Pixels.Length; offset += 4)
            if (frame.Pixels[offset] != 255) throw new ArgumentException("Stamp destination must be opaque.");
        var pin = GCHandle.Alloc(frame.Pixels, GCHandleType.Pinned);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque),
                pin.AddrOfPinnedObject(), checked(frame.Width * 4)) ?? throw new NotSupportedException("Stamp surface unavailable.");
            DrawLayers(surface.Canvas, pageToFrame, layers, token, frame.Pixels);
            surface.Canvas.Flush(); token.ThrowIfCancellationRequested();
        }
        finally { pin.Free(); }
    }

    /// <summary>Shares exact stamp geometry/sampling with a transparent native PDF overlay canvas.</summary>
    internal static void DrawLayers(SKCanvas canvas, AnnotationRasterTransform pageToFrame,
        IEnumerable<StampRasterLayer> layers, CancellationToken token, byte[]? destination = null, bool copyForRetainedCanvas = false)
    {
            int count = 0; long retainedBytes = 0;
            foreach (var layer in layers)
            {
                token.ThrowIfCancellationRequested();
                if (++count > 4096) throw new NotSupportedException("Stamp layer limit exceeded.");
                ArgumentNullException.ThrowIfNull(layer); ArgumentNullException.ThrowIfNull(layer.Image);
                layer.BitmapToPage.Validate(); var image = layer.Image; ValidatePixels(image.Width, image.Height, image.Pixels);
                if (destination is not null && ReferenceEquals(destination, image.Pixels)) throw new ArgumentException("Stamp source must not alias destination.");
                if (copyForRetainedCanvas && (retainedBytes += image.Pixels.LongLength) > IPdfAnnotationAppearance.MaximumRequestBytes)
                    throw new NotSupportedException("Retained PDF stamp pixels exceed their byte budget.");
                var matrix = Compose(layer.BitmapToPage, pageToFrame);
                int save = canvas.Save(); var source = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
                try
                {
                    canvas.SetMatrix(matrix);
                    using var pixmap = new SKPixmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul),
                        source.AddrOfPinnedObject(), checked(image.Width * 4));
                    // A PDF canvas can retain the image after DrawImage until serialization. Its native
                    // copy must own those pixels independently of this short managed pin.
                    using var native = (copyForRetainedCanvas ? SKImage.FromPixelCopy(pixmap) : SKImage.FromPixels(pixmap))
                        ?? throw new NotSupportedException("Stamp pixels unavailable.");
                    canvas.DrawImage(native, new SKRect(0, 0, image.Width, image.Height), new SKSamplingOptions(SKFilterMode.Linear));
                }
                finally { source.Free(); canvas.RestoreToCount(save); }
            }
    }

    /// <summary>Composes affine axes directly to avoid subtraction loss for stamps with distant/offscreen anchors.</summary>
    private static SKMatrix Compose(AnnotationRasterTransform source, AnnotationRasterTransform target)
    {
        var origin = target.Map(source.X, source.Y);
        static float Finite(double value) => double.IsFinite(value) && Math.Abs(value) <= 10_000_000
            ? (float)value : throw new NotSupportedException("Stamp device geometry exceeds supported bounds.");
        return new(Finite(target.XX * source.XX + target.YX * source.XY), Finite(target.XX * source.YX + target.YX * source.YY), Finite(origin.X),
            Finite(target.XY * source.XX + target.YY * source.XY), Finite(target.XY * source.YX + target.YY * source.YY), Finite(origin.Y), 0, 0, 1);
    }
    private static void ValidatePixels(int width, int height, byte[] pixels)
    {
        if (width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension ||
            (long)width * height > PageProtocol.MaxPixels || pixels is null || pixels.LongLength != (long)width * height * 4)
            throw new NotSupportedException("Invalid stamp pixel buffer.");
    }
}
