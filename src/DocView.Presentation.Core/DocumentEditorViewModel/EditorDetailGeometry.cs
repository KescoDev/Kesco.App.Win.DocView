using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Точная исходная обрезка и размещение в существующей логической геометрии наложения полной страницы.</summary>
public sealed record EditorDetailViewport(EditingRectangle Source, EditingRectangle Placement, int Width, int Height);

/// <summary>Чистое преобразование видимых DIP в исходную область интереса по существующей обрезке и преобразованию D4.</summary>
public static class EditorDetailGeometry
{
    /// <summary>Запрашивает детализацию только при недостаточной плотности обзора; TIFF не выдумывает исходные отсчёты.</summary>
    public static EditorDetailViewport? For(EditingPage page, EditorDisplayLayout layout, EditorViewportMetrics viewport,
        double scrollX, double scrollY)
    {
        page.Validate(); viewport.Validate();
        if (!double.IsFinite(scrollX) || !double.IsFinite(scrollY) || scrollX < 0 || scrollY < 0)
            throw new ArgumentOutOfRangeException(nameof(scrollX));
        double densityX = layout.Width * viewport.PixelsPerUnitX / layout.RenderWidth;
        double densityY = layout.Height * viewport.PixelsPerUnitY / layout.RenderHeight;
        if (densityX <= 1.01 && densityY <= 1.01) return null;
        // Увеличение растрового изображения, уже отрисованного в собственном разрешении, не выявляет
        // дополнительных исходных отсчётов. Сохраняем векторные детали PDF и уменьшенную растровую область ROI.
        if (page.Geometry.Space != EditingCoordinateSpace.PdfPoints &&
            layout.RenderWidth >= layout.Geometry.Width && layout.RenderHeight >= layout.Geometry.Height) return null;
        double left = Math.Min(scrollX, layout.Width), top = Math.Min(scrollY, layout.Height);
        double right = Math.Min(layout.Width, left + viewport.Width), bottom = Math.Min(layout.Height, top + viewport.Height);
        if (right <= left || bottom <= top) return null;
        var displayed = EditingRectangle.Between(layout.ToDisplayedNative(new(left, top)), layout.ToDisplayedNative(new(right, bottom)));
        var source = page.Transform.SelectionToSource(displayed, page.Crop);
        if (page.Geometry.Space != EditingCoordinateSpace.PdfPoints)
        {
            double x = Math.Floor(source.X), y = Math.Floor(source.Y);
            source = new(x, y, Math.Ceiling(source.Right) - x, Math.Ceiling(source.Bottom) - y);
        }
        source = source.Intersect(page.Crop);
        if (!page.Geometry.AllowsCrop(source)) return null;
        var placement = EditingRectangle.Between(layout.ToView(page.Transform.ToDisplay(new(source.X, source.Y), page.Crop)),
            layout.ToView(page.Transform.ToDisplay(new(source.Right, source.Bottom), page.Crop)));
        double pixelsX = placement.Width * viewport.PixelsPerUnitX, pixelsY = placement.Height * viewport.PixelsPerUnitY;
        if (page.Geometry.Space != EditingCoordinateSpace.PdfPoints)
        {
            var native = page.Transform.OutputGeometry(page.Geometry, source);
            pixelsX = Math.Min(pixelsX, native.Width); pixelsY = Math.Min(pixelsY, native.Height);
        }
        double cap = Math.Min(1, Math.Min(PageProtocol.MaxDimension / Math.Max(pixelsX, pixelsY),
            Math.Sqrt(PageProtocol.MaxPixels / (pixelsX * pixelsY))));
        int width = Math.Max(1, (int)Math.Floor(pixelsX * cap)), height = Math.Max(1, (int)Math.Floor(pixelsY * cap));
        if ((long)width * height > PageProtocol.MaxPixels) height = PageProtocol.MaxPixels / width;
        return new(source, placement, width, height);
    }
}
