using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Legacy editor display choices, independent of physical content transforms and saved output.</summary>
public enum EditorDisplayMode
{
    /// <summary>Percentage of the original source pixel grid.</summary>
    PixelPercent,
    /// <summary>Fill available logical width with source pixel aspect.</summary>
    FitWidth,
    /// <summary>Fill available logical height with source pixel aspect.</summary>
    FitHeight,
    /// <summary>Fit the complete page inside the available viewport.</summary>
    FitPage,
    /// <summary>Use source physical density and explicitly supplied current-monitor physical density.</summary>
    PhysicalSize
}

/// <summary>Measured platform view metrics; physical monitor density is optional and never inferred from logical UI scaling.</summary>
/// <remarks>WPF/Avalonia adapters supply logical viewport size and device pixels per logical unit.
/// A Windows metadata adapter may supply OS-reported monitor pixels/inch; this does not prove physical calibration.</remarks>
public readonly record struct EditorViewportMetrics(double Width, double Height, double PixelsPerUnitX = 1,
    double PixelsPerUnitY = 1, double? PhysicalPixelsPerInchX = null, double? PhysicalPixelsPerInchY = null)
{
    /// <summary>Rejects invalid/unknown-as-zero measurements before computing layout or native render caps.</summary>
    public void Validate()
    {
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 ||
            !double.IsFinite(PixelsPerUnitX) || !double.IsFinite(PixelsPerUnitY) || PixelsPerUnitX <= 0 || PixelsPerUnitY <= 0 ||
            PhysicalPixelsPerInchX is { } x && (!double.IsFinite(x) || x <= 0) ||
            PhysicalPixelsPerInchY is { } y && (!double.IsFinite(y) || y <= 0))
            throw new ArgumentException("Invalid editor display metrics.");
    }
}

/// <summary>One pure post-crop/post-transform layout, with separately bounded rendition caps and full native coordinate mapping.</summary>
/// <remarks>No pixels are owned. Logical size can exceed the viewport, while render caps remain at most 4M pixels.
/// The View subtracts image origin/scroll once, then passes image-relative points here. Source inverse crop/D4
/// mapping belongs to the existing selection/annotation models, not this layout. Outside drag points are not clipped.</remarks>
public sealed record EditorDisplayLayout(EditingPageGeometry Geometry, double Width, double Height,
    int RenderWidth, int RenderHeight, double PixelScaleX, double PixelScaleY)
{
    /// <summary>Maps logical image-relative pointer coordinates independently on both axes without source transform or clipping.</summary>
    public EditingPoint ToDisplayedNative(EditingPoint point)
    {
        Finite(point); var result = new EditingPoint(point.X * Geometry.Width / Width, point.Y * Geometry.Height / Height);
        Finite(result); return result;
    }
    /// <summary>Maps an existing displayed-native overlay to logical image-relative coordinates, including off-page retained geometry.</summary>
    public EditingPoint ToView(EditingPoint point)
    {
        Finite(point); var result = new EditingPoint(point.X * Width / Geometry.Width, point.Y * Height / Geometry.Height);
        Finite(result); return result;
    }
    private static void Finite(EditingPoint point)
    { if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) throw new ArgumentException("Invalid display point."); }
}

/// <summary>Portable legacy source-grid sizing and XY mapping; no renderer, OS API or physical-DPI fallback.</summary>
public static class EditorDisplayGeometry
{
    /// <summary>Fits a current source rectangle after crop/D4 mapping, without reading pixels or editing the graph.</summary>
    public static (double Scale, double ScrollX, double ScrollY) FitSelection(EditingPage page, EditingRectangle source,
        EditorViewportMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(page); page.Validate(); metrics.Validate();
        if (!page.Geometry.AllowsCrop(source) || source.Intersect(page.Crop) != source)
            throw new ArgumentException("Selection is outside the current cropped page.", nameof(source));
        var displayed = EditingRectangle.Between(page.Transform.ToDisplay(new(source.X, source.Y), page.Crop),
            page.Transform.ToDisplay(new(source.Right, source.Bottom), page.Crop));
        var unit = For(page, EditorDisplayMode.PixelPercent, 1, metrics);
        double width = displayed.Width * unit.Width / unit.Geometry.Width;
        double height = displayed.Height * unit.Height / unit.Geometry.Height;
        double scale = Math.Clamp(Math.Min(metrics.Width / width, metrics.Height / height), MinimumScale, MaximumScale);
        var next = For(page, EditorDisplayMode.PixelPercent, scale, metrics);
        return (scale, Math.Clamp(displayed.X * next.Width / next.Geometry.Width, 0, Math.Max(0, next.Width - metrics.Width)),
            Math.Clamp(displayed.Y * next.Height / next.Geometry.Height, 0, Math.Max(0, next.Height - metrics.Height)));
    }
    /// <summary>Lower safe custom scale (1%); legacy unbounded ZoomOut could eventually produce a zero-size drawing.</summary>
    public const double MinimumScale = 0.01;
    /// <summary>Legacy upper scale, 10000%, independent of the bounded native rendition allocation.</summary>
    public const double MaximumScale = 100;

    /// <summary>Calculates display size and render demand from captured native metadata and explicit view metrics.</summary>
    /// <exception cref="ArgumentException">Page/metrics/mode/custom scale are invalid.</exception>
    /// <exception cref="NotSupportedException">Physical density is unknown or calculated layout cannot be represented safely.</exception>
    public static EditorDisplayLayout For(EditingPage page, EditorDisplayMode mode, double scale, EditorViewportMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(page); page.Validate(); metrics.Validate();
        if (!Enum.IsDefined(mode) || !double.IsFinite(scale) || scale < MinimumScale || scale > MaximumScale)
            throw new ArgumentException("Invalid editor display choice.");
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        double referenceWidth = page.Crop.Width, referenceHeight = page.Crop.Height;
        if (page.Geometry.Space == EditingCoordinateSpace.PdfPoints)
        {
            var grid = StampGeometry.PdfPageSpace(page.Geometry.Width, page.Geometry.Height);
            referenceWidth *= grid.Width / page.Geometry.Width; referenceHeight *= grid.Height / page.Geometry.Height;
        }
        if ((page.Transform.QuarterTurns & 1) != 0) (referenceWidth, referenceHeight) = (referenceHeight, referenceWidth);
        double width, height;
        if (mode == EditorDisplayMode.PhysicalSize)
        {
            if (geometry.DpiX is not { } dpiX || geometry.DpiY is not { } dpiY ||
                metrics.PhysicalPixelsPerInchX is not { } screenX || metrics.PhysicalPixelsPerInchY is not { } screenY)
                throw new NotSupportedException("Physical display density is unavailable.");
            width = geometry.Width / dpiX * screenX / metrics.PixelsPerUnitX;
            height = geometry.Height / dpiY * screenY / metrics.PixelsPerUnitY;
        }
        else
        {
            double ratio = mode switch
            {
                EditorDisplayMode.FitWidth => metrics.Width / referenceWidth,
                EditorDisplayMode.FitHeight => metrics.Height / referenceHeight,
                EditorDisplayMode.FitPage => Math.Min(metrics.Width / referenceWidth, metrics.Height / referenceHeight),
                _ => scale
            };
            width = referenceWidth * ratio; height = referenceHeight * ratio;
        }
        double pixelsX = width * metrics.PixelsPerUnitX, pixelsY = height * metrics.PixelsPerUnitY;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 ||
            !double.IsFinite(pixelsX) || !double.IsFinite(pixelsY) || pixelsX <= 0 || pixelsY <= 0 || !double.IsFinite(pixelsX * pixelsY))
            throw new NotSupportedException("Editor display extent cannot be represented.");
        double limit = Math.Min(1, Math.Min(PageProtocol.MaxDimension / Math.Max(pixelsX, pixelsY),
            Math.Sqrt(PageProtocol.MaxPixels / (pixelsX * pixelsY))));
        int renderWidth = Math.Max(1, (int)Math.Floor(pixelsX * limit));
        int renderHeight = Math.Max(1, (int)Math.Floor(pixelsY * limit));
        // Rounding a sub-pixel axis up to one must not invalidate the shared protocol pixel cap.
        if ((long)renderWidth * renderHeight > PageProtocol.MaxPixels) renderHeight = PageProtocol.MaxPixels / renderWidth;
        return new(geometry, width, height, renderWidth, renderHeight, width / referenceWidth, height / referenceHeight);
    }
}
