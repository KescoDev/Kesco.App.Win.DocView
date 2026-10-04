using System.Collections.Immutable;
using System.Globalization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Shared physical geometry and new-note projection for admitted raster pages entering native PDF output.</summary>
/// <remarks>Only the PDF writer calls this after sealed source admission. Known XY density is required;
/// notes require isotropic density and full crop. No preview pixels, UI default DPI or EXIF transform enters
/// this projection: normalized source geometry is already captured by the editing session.</remarks>
internal static class PdfRasterPageConversion
{
    /// <summary>Replaces normalized pixel facts with actual PDF points after native embedding; retains user flip/rotation exactly once.</summary>
    internal static NativeOutputPage ConvertIntent(NativeOutputPage intent, NativeEditingPage converted) => intent with
    {
        Edits = ConvertEdits(intent, converted),
        Page = converted,
        Crop = new(0, 0, converted.Width, converted.Height, intent.Crop.FlipX, intent.Crop.FlipY)
    };

    /// <summary>Projects new isotropic-density raster notes into the actual PDF page without changing physical font size or source metadata.</summary>
    /// <remarks>Called only after raster admission. Actual native page extents account for PDFium float storage;
    /// both edges are mapped independently so a full-width mark stays inside that page. Stroke width remains
    /// a physical point measure. Non-square density requires an explicit anisotropic text/stroke contract.</remarks>
    internal static ImmutableArray<NativeAnnotationEdit> ConvertEdits(NativeOutputPage intent, NativeEditingPage converted)
    {
        if (intent.Edits.IsDefaultOrEmpty) return [];
        if (intent.Page.DpiX is not { } dpi || dpi <= 0 || intent.Page.DpiY != dpi) throw new UnsupportedDocumentFeaturesException();
        var edits = ImmutableArray.CreateBuilder<NativeAnnotationEdit>(intent.Edits.Length);
        // Local raster preview follows Wang's stable numeric layer-index order; keep the same stacking in PDF.
        foreach (var edit in intent.Edits.OrderBy(edit => int.TryParse(edit.IndexLabel, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? index : int.MaxValue))
        {
            edit.Validate(); var bounds = edit.Bounds;
            if (edit.SourceOrdinal is not null || bounds.X < 0 || bounds.Y < 0 || bounds.X + bounds.Width > intent.Page.Width ||
                bounds.Y + bounds.Height > intent.Page.Height) throw new UnsupportedDocumentFeaturesException();
            double left = bounds.X / intent.Page.Width * converted.Width, right = (bounds.X + bounds.Width) / intent.Page.Width * converted.Width;
            double top = bounds.Y / intent.Page.Height * converted.Height, bottom = (bounds.Y + bounds.Height) / intent.Page.Height * converted.Height;
            var convertedEdit = edit with { Bounds = new(left, top, right - left, bottom - top), Style = edit.Style with { LineWidth = edit.Style.LineWidth * 72 / dpi } };
            convertedEdit.Validate(); edits.Add(convertedEdit);
        }
        return edits.MoveToImmutable();
    }

    /// <summary>PDF points in the declared orientation; no arbitrary fallback resolution or source rasterization.</summary>
    internal static (double Width, double Height) PhysicalSize(NativeEditingPage page)
    {
        if (page.DpiX is not { } x || page.DpiY is not { } y) throw new UnsupportedDocumentFeaturesException();
        double width = page.Width * 72 / x, height = page.Height * 72 / y;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is <= 0 or > 200000 || height is <= 0 or > 200000)
            throw new UnsupportedDocumentFeaturesException();
        return (width, height);
    }
}
