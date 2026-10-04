namespace DocView.Imaging.Contracts;

/// <summary>Metadata-only legacy PDF full grid and covering source ROI, before user flips/quarter turns.</summary>
/// <remarks>Used by worker admission/rendering and Application's predetermined output receipt. Original
/// PDF crop remains in points; these integer bounds describe only explicit target rasterization. No codec,
/// UI, pixels, file, permission or display-cache ownership is implied.</remarks>
public readonly record struct PdfRasterWindow(int GridWidth, int GridHeight, int Left, int Top, int Width, int Height, int Dpi)
{
    /// <summary>Pixel charge for the selected ROI; worker allocation/request limits are separate from geometry.</summary>
    public long Pixels => (long)Width * Height;
}

/// <summary>Shared explicit PDF rasterization geometry without native decoding or provider dependencies.</summary>
public static class PdfRasterGeometry
{
    /// <summary>Describes the legacy SizeF/int grid and outward source crop edges, independently of viewport resolution.</summary>
    /// <remarks>Application uses this before provider dispatch; workers use exactly the same metadata for
    /// mono or TIFF source samples. Rendering budgets are enforced by the worker, not silently rescaled here.</remarks>
    public static PdfRasterWindow Describe(double widthPoints, double heightPoints, PageRenderRegion crop)
    {
        ArgumentNullException.ThrowIfNull(crop); crop.ValidateWithin(widthPoints, heightPoints, integralPixels: false);
        var grid = StampGeometry.PdfPageSpace(widthPoints, heightPoints);
        int left = Math.Clamp((int)Math.Floor(crop.X * grid.Width / widthPoints), 0, grid.Width);
        int top = Math.Clamp((int)Math.Floor(crop.Y * grid.Height / heightPoints), 0, grid.Height);
        int right = Math.Clamp((int)Math.Ceiling((crop.X + crop.Width) * grid.Width / widthPoints), 0, grid.Width);
        int bottom = Math.Clamp((int)Math.Ceiling((crop.Y + crop.Height) * grid.Height / heightPoints), 0, grid.Height);
        var result = new PdfRasterWindow(grid.Width, grid.Height, left, top, right - left, bottom - top, checked((int)grid.DpiX));
        if (result.Width <= 0 || result.Height <= 0) throw new NotSupportedException("PDF raster crop has no source-grid pixels.");
        return result;
    }
}
