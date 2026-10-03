namespace DocView.Imaging.Contracts;

/// <summary>Source edge-coordinate to display-pixel affine map, independent of GDI/WPF/Avalonia.</summary>
/// <remarks>Shared with portable pointer mapping and the isolated worker. Source orientation/crop/flips/rotation are composed once
/// by the imaging adapter; this contract never rewrites native coordinates or authorizes editing.</remarks>
public readonly record struct AnnotationRasterTransform(double XX, double XY, double YX, double YY, double X, double Y)
{
    /// <summary>Maps one finite source point; the rasterizer validates the matrix before native drawing.</summary>
    public (double X, double Y) Map(double x, double y) => (XX * x + YX * y + X, XY * x + YY * y + Y);

    /// <summary>Rejects nonfinite/degenerate viewport maps before native resource acquisition.</summary>
    public void Validate()
    {
        if (!double.IsFinite(XX) || !double.IsFinite(XY) || !double.IsFinite(YX) || !double.IsFinite(YY) ||
            !double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(XX * YY - XY * YX) || XX * YY - XY * YX == 0)
            throw new ArgumentException("Invalid annotation viewport map.");
    }
}

/// <summary>One top-down straight-alpha BGRA embedded image, borrowed until this layer has been drawn.</summary>
/// <remarks>The sequential producer owns Pixels, validates its native encoding and releases its reference
/// after enumeration advances. No file, URL, native handle or permission is represented.</remarks>
public sealed record AnnotationRasterImage(int Width, int Height, byte[] Pixels);

/// <summary>Worker-local source-space draw primitive; ordering/filtering belong to the producer, never the backend.</summary>
/// <remarks>Kind uses verified Wang 1/2 image, 5 frame, 6 marker, 7 text, 10 note; kind 0 explicitly
/// represents the source's no-shape branch (only an embedded image, if present). Rotation is source mark
/// RotateFlipType+1, not page rotation. TextOrientation is source tenths of degrees. Bounds/style/font/text
/// and optional image are borrowed content and must never enter operational diagnostics.</remarks>
public sealed record AnnotationRasterLayer(uint Kind, NativeAnnotationBounds Bounds, NativeAnnotationStyle Style,
    int Rotation = 1, int TextOrientation = 0, string? Text = null, AnnotationRasterImage? Image = null);

/// <summary>Borrowed viewport geometry and captured physical page DPI for source-compatible point fonts.</summary>
/// <remarks>Null DPI is unknown, not a request for an invented default. Shape/image-only drawing does not
/// require physical DPI. VisibleBounds is in original source coordinates and bounds native clipping work.</remarks>
public sealed record AnnotationRasterViewport(AnnotationRasterTransform Transform, NativeAnnotationBounds VisibleBounds,
    double? DpiX, double? DpiY);

/// <summary>Replaceable worker-only raster backend drawing ordered layers into one private bounded display frame.</summary>
/// <remarks>The caller exclusively owns and permits mutation of frame.Pixels; never pass a shared cache/UI
/// frame. Enumeration may decode one bounded embedded image at a time. Calls are synchronous, sequential,
/// off the UI thread in a deadline/job-limited worker. The backend borrows inputs and disposes every native
/// resource before returning, retaining no fonts/pins/images or source data. Cancellation is checked per
/// layer; the parent process deadline bounds an uninterruptible native draw. Any failure discards the entire
/// private frame; partial pixels must not be published. The TIFF Burn adapter may also supply one admitted
/// opaque RGB8 output tile; its precision admission, encoding and closed-output verification stay outside
/// this backend. Drawing alone is not proof of native Burn/save fidelity.</remarks>
public interface IAnnotationRasterizer
{
    /// <summary>Draws all explicitly visible layers; throws on unsupported content instead of returning a silently incomplete frame.</summary>
    void Draw(PageFrame frame, AnnotationRasterViewport viewport, IEnumerable<AnnotationRasterLayer> layers, CancellationToken token);
}
