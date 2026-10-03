using BitMiracle.LibTiff.Classic;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Captures optional legacy stamp coordinates from the same open decoder/source that produced the base frame.</summary>
/// <remarks>No second file read, native allocation or authority. Unknown source-space capability returns null;
/// ordinary preview remains available but the stamp workflow must report unsupported geometry explicitly.</remarks>
internal static class StampPageViewFactory
{
    internal static StampPageView? Pdf(double sourceWidth, double sourceHeight, PageRequest request, PageFrame frame)
    {
        StampPageSpace page;
        try { page = StampGeometry.PdfPageSpace(sourceWidth, sourceHeight); }
        catch (UnsupportedDocumentFeaturesException) { return null; }
        var region = request.Region ?? new(0, 0, sourceWidth, sourceHeight);
        var points = AnnotationPageGeometry.Map(region, request.QuarterTurns, frame.Width, frame.Height);
        double xScale = sourceWidth / page.Width, yScale = sourceHeight / page.Height;
        var map = new AnnotationRasterTransform(points.XX * xScale, points.XY * xScale,
            points.YX * yScale, points.YY * yScale, points.X, points.Y);
        var result = new StampPageView(page, map, request.PageIndex, request.QuarterTurns); result.Validate(); return result;
    }

    /// <summary>Admits only orientation=1 until the original WIC-versus-TIFF orientation coordinate path has been verified.</summary>
    internal static StampPageView? Tiff(Tiff file, int orientation, int width, int height, PageRequest request, PageFrame frame)
    {
        if (orientation != 1) return null;
        int unit = file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt();
        double? Density(TiffTag tag)
        {
            double? value = file.GetField(tag)?[0].ToDouble();
            return unit switch { 2 => value, 3 => value * 2.54, _ => null };
        }
        double? x = Density(TiffTag.XRESOLUTION), y = Density(TiffTag.YRESOLUTION);
        if (x is not > 0 || y is not > 0 || !double.IsFinite(x.Value) || !double.IsFinite(y.Value)) return null;
        var region = request.Region ?? new(0, 0, width, height);
        var result = new StampPageView(new(width, height, x.Value, y.Value),
            AnnotationPageGeometry.Map(region, request.QuarterTurns, frame.Width, frame.Height), request.PageIndex, request.QuarterTurns);
        result.Validate(); return result;
    }
}
