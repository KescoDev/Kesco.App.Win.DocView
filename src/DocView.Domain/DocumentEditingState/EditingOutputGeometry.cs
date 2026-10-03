namespace DocView.Domain;

/// <summary>Physical output geometry expected by both preparation and Application receipt validation.</summary>
/// <remarks>Uses the already cropped/rotated page, so density axes are swapped only by that transform.
/// Pixel-to-point conversion requires both recorded densities; PDF rasterization needs an explicit separate
/// resolution policy and is never inferred here. This determines expected geometry, not writer capability.</remarks>
public static class EditingOutputGeometry
{
    /// <summary>Projects captured page intent into the selected container's coordinate space without changing the editing graph.</summary>
    public static EditingPageGeometry For(EditingPage page, EditingOutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(page); page.Validate();
        if (!Enum.IsDefined(format)) throw new ArgumentException("Invalid output format.");
        var transformed = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (format == EditingOutputFormat.Pdf && transformed.Space == EditingCoordinateSpace.Pixels)
        {
            if (transformed.DpiX is not { } x || transformed.DpiY is not { } y)
                throw new NotSupportedException("Physical resolution is required for PDF conversion.");
            var points = new EditingPageGeometry(transformed.Width * 72 / x, transformed.Height * 72 / y, 72, 72, EditingCoordinateSpace.PdfPoints);
            points.Validate(); return points;
        }
        if (format == EditingOutputFormat.Tiff && transformed.Space == EditingCoordinateSpace.PdfPoints)
            throw new NotSupportedException("Explicit rasterization resolution is required for TIFF conversion.");
        return transformed;
    }
}
