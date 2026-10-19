using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Predetermines a native output receipt from captured editing intent, independently of provider output.</summary>
/// <remarks>Shared by the editing consumer and technical artifact provider before dispatch. Only PDF-to-TIFF
/// opts into the explicit legacy source-grid policy; Domain still rejects callers omitting a rasterization
/// policy. No codec, file, UI, pixel allocation or permission is involved; worker admission caps are separate.</remarks>
public static class EditingOutputGeometryPolicy
{
    /// <summary>Returns expected physical geometry after user rotation, with the original source/draft untouched.</summary>
    public static EditingPageGeometry For(EditingPage page, EditingOutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(page); page.Validate(); EditingPageGeometry? rasterized = null;
        if (format == EditingOutputFormat.Tiff && page.Geometry.Space == EditingCoordinateSpace.PdfPoints)
        {
            var crop = page.Crop;
            var window = PdfRasterGeometry.Describe(page.Geometry.Width, page.Geometry.Height, new(crop.X, crop.Y, crop.Width, crop.Height));
            rasterized = new(window.Width, window.Height, window.Dpi, window.Dpi, EditingCoordinateSpace.Pixels);
        }
        return EditingOutputGeometry.For(page, format, rasterized);
    }
}
