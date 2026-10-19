namespace DocView.Imaging.Contracts;

/// <summary>Только метаданные прежней полной сетки PDF и покрывающей исходной области до пользовательских отражений и четвертей оборота.</summary>
/// <remarks>Used by worker admission/rendering and Application's predetermined output receipt. Original
/// PDF crop remains in points; these integer bounds describe only explicit target rasterization. No codec,
/// UI, pixels, file, permission or display-cache ownership is implied.</remarks>
public readonly record struct PdfRasterWindow(int GridWidth, int GridHeight, int Left, int Top, int Width, int Height, int Dpi)
{
    /// <summary>Пиксельный объём выбранной области; ограничения памяти и запросов рабочего процесса отделены от геометрии.</summary>
    public long Pixels => (long)Width * Height;
}

/// <summary>Общая явная геометрия растеризации PDF без декодирования средствами формата и зависимостей поставщика.</summary>
public static class PdfRasterGeometry
{
    /// <summary>Описывает прежнюю сетку SizeF/int и округлённые наружу исходные границы обрезки независимо от разрешения видимой области.</summary>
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
