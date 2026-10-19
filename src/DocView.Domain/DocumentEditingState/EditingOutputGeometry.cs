namespace DocView.Domain;

/// <summary>Ожидаемая физическая геометрия результата для подготовки и проверки квитанции слоем приложения.</summary>
/// <remarks>Uses the already cropped/rotated page, so density axes are swapped only by that transform.
/// Pixel-to-point conversion requires both recorded densities; PDF rasterization needs an explicit supplied
/// cropped pixel geometry and is never inferred here. This determines expected geometry, not writer capability.</remarks>
public static class EditingOutputGeometry
{
    /// <summary>Переводит зафиксированное намерение страницы в координаты выбранного контейнера без изменения графа редактирования.</summary>
    /// <param name="page">Captured immutable source/crop/user transform, independent of rendered output.</param>
    /// <param name="format">Explicit selected output container.</param>
    /// <param name="rasterizedPdfCrop">Optional predetermined pixel crop with known density, before user rotation;
    /// required only for PDF-to-TIFF. Application owns the explicit render policy; Domain never selects DPI.</param>
    public static EditingPageGeometry For(EditingPage page, EditingOutputFormat format, EditingPageGeometry? rasterizedPdfCrop = null)
    {
        ArgumentNullException.ThrowIfNull(page); page.Validate();
        if (!Enum.IsDefined(format)) throw new ArgumentException("Invalid output format.");
        if (rasterizedPdfCrop is not null && (format != EditingOutputFormat.Tiff || page.Geometry.Space != EditingCoordinateSpace.PdfPoints))
            throw new ArgumentException("Rasterized crop applies only to explicit PDF TIFF conversion.", nameof(rasterizedPdfCrop));
        var transformed = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (format == EditingOutputFormat.Pdf && transformed.Space == EditingCoordinateSpace.Pixels)
        {
            if (transformed.DpiX is not { } x || transformed.DpiY is not { } y)
                throw new NotSupportedException("Physical resolution is required for PDF conversion.");
            var points = new EditingPageGeometry(transformed.Width * 72 / x, transformed.Height * 72 / y, 72, 72, EditingCoordinateSpace.PdfPoints);
            points.Validate(); return points;
        }
        if (format == EditingOutputFormat.Tiff && transformed.Space == EditingCoordinateSpace.PdfPoints)
        {
            var raster = rasterizedPdfCrop ?? throw new NotSupportedException("Explicit rasterization resolution is required for TIFF conversion.");
            raster.Validate();
            if (raster.Space != EditingCoordinateSpace.Pixels || raster.Width != Math.Truncate(raster.Width) || raster.Height != Math.Truncate(raster.Height) ||
                raster.DpiX is null || raster.DpiY is null) throw new ArgumentException("Invalid explicit rasterized crop geometry.", nameof(rasterizedPdfCrop));
            return page.Transform.OutputGeometry(raster, raster.Bounds);
        }
        return transformed;
    }

    /// <summary>Проверяет подготовленную геометрию с представимой точностью выбранного контейнера без изменения исходных измерений.</summary>
    /// <remarks>Application and the artifact provider share this receipt guard. TIFF densities may be exactly
    /// the original value or its exact binary32 projection, matching the legacy native TIFF API; no general
    /// epsilon, unknown-density default or pixel resampling is accepted. PDF uses native point precision.
    /// Concrete writers must also verify their own pixel/tag/source evidence before issuing a receipt.</remarks>
    public static bool MatchesPrepared(EditingPageGeometry actual, EditingPageGeometry expected, EditingOutputFormat format)
    {
        actual.Validate(); expected.Validate();
        if (!Enum.IsDefined(format)) throw new ArgumentException("Invalid output format.");
        if ((format == EditingOutputFormat.Pdf) != (expected.Space == EditingCoordinateSpace.PdfPoints)) return false;
        bool Density(double? observed, double? requested) => observed == requested ||
            format == EditingOutputFormat.Tiff && observed is { } value && requested is { } source &&
            float.IsFinite((float)source) && (float)source > 0 && value == (double)(float)source;
        bool Extent(double observed, double requested) => expected.Space == EditingCoordinateSpace.Pixels
            ? observed == requested : Math.Abs(observed - requested) <= Math.Max(0.001, Math.Abs(requested) * 0.000001);
        return actual.Space == expected.Space && Density(actual.DpiX, expected.DpiX) && Density(actual.DpiY, expected.DpiY) &&
            Extent(actual.Width, expected.Width) && Extent(actual.Height, expected.Height);
    }
}
