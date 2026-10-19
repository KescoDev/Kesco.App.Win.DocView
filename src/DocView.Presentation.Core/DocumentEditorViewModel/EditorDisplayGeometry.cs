using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Варианты отображения прежнего редактора, независимые от физических преобразований содержимого и сохранённого вывода.</summary>
public enum EditorDisplayMode
{
    /// <summary>Процент исходной пиксельной сетки.</summary>
    PixelPercent,
    /// <summary>Заполнение доступной логической ширины с исходным соотношением сторон пикселей.</summary>
    FitWidth,
    /// <summary>Заполнение доступной логической высоты с исходным соотношением сторон пикселей.</summary>
    FitHeight,
    /// <summary>Вписывание целой страницы в доступную область просмотра.</summary>
    FitPage,
    /// <summary>Использование исходной физической плотности и явно переданной физической плотности текущего монитора.</summary>
    PhysicalSize
}

/// <summary>Измеренные параметры платформенного представления; физическая плотность монитора необязательна и не выводится из логического масштаба интерфейса.</summary>
/// <remarks>WPF/Avalonia adapters supply logical viewport size and device pixels per logical unit.
/// A Windows metadata adapter may supply OS-reported monitor pixels/inch; this does not prove physical calibration.</remarks>
public readonly record struct EditorViewportMetrics(double Width, double Height, double PixelsPerUnitX = 1,
    double PixelsPerUnitY = 1, double? PhysicalPixelsPerInchX = null, double? PhysicalPixelsPerInchY = null)
{
    /// <summary>Отклоняет неверные измерения и неизвестные значения, заданные нулём, до расчёта раскладки или пределов исходного отображения.</summary>
    public void Validate()
    {
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 ||
            !double.IsFinite(PixelsPerUnitX) || !double.IsFinite(PixelsPerUnitY) || PixelsPerUnitX <= 0 || PixelsPerUnitY <= 0 ||
            PhysicalPixelsPerInchX is { } x && (!double.IsFinite(x) || x <= 0) ||
            PhysicalPixelsPerInchY is { } y && (!double.IsFinite(y) || y <= 0))
            throw new ArgumentException("Invalid editor display metrics.");
    }
}

/// <summary>Одна чистая раскладка после обрезки и преобразований с отдельно ограниченными размерами отображения и полным отображением исходных координат.</summary>
/// <remarks>No pixels are owned. Logical size can exceed the viewport, while render caps remain at most 4M pixels.
/// The View subtracts image origin/scroll once, then passes image-relative points here. Source inverse crop/D4
/// mapping belongs to the existing selection/annotation models, not this layout. Outside drag points are not clipped.</remarks>
public sealed record EditorDisplayLayout(EditingPageGeometry Geometry, double Width, double Height,
    int RenderWidth, int RenderHeight, double PixelScaleX, double PixelScaleY)
{
    /// <summary>Преобразует логические координаты указателя относительно изображения независимо по обеим осям без исходного преобразования и обрезки.</summary>
    public EditingPoint ToDisplayedNative(EditingPoint point)
    {
        Finite(point); var result = new EditingPoint(point.X * Geometry.Width / Width, point.Y * Geometry.Height / Height);
        Finite(result); return result;
    }
    /// <summary>Преобразует существующее наложение в показанных исходных координатах в логические координаты изображения, включая сохранённую геометрию за страницей.</summary>
    public EditingPoint ToView(EditingPoint point)
    {
        Finite(point); var result = new EditingPoint(point.X * Width / Geometry.Width, point.Y * Height / Geometry.Height);
        Finite(result); return result;
    }
    private static void Finite(EditingPoint point)
    { if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) throw new ArgumentException("Invalid display point."); }
}

/// <summary>Независимый расчёт размеров исходной сетки и преобразование XY прежнего приложения без отрисовщика, API ОС и подстановки физического DPI.</summary>
public static class EditorDisplayGeometry
{
    /// <summary>Вписывает текущий исходный прямоугольник после обрезки и преобразования D4 без чтения пикселей и изменения графа.</summary>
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
    /// <summary>Нижний безопасный собственный масштаб (1%); прежний неограниченный ZoomOut мог привести к нулевому размеру рисунка.</summary>
    public const double MinimumScale = 0.01;
    /// <summary>Верхний прежний масштаб 10000%, независимый от ограниченного выделения памяти для исходного отображения.</summary>
    public const double MaximumScale = 100;

    /// <summary>Вычисляет размер отображения и потребность отрисовки по зафиксированным исходным метаданным и явным параметрам вида.</summary>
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
        // Округление размера оси меньше пикселя вверх до единицы не должно нарушать общий предел пикселей протокола.
        if ((long)renderWidth * renderHeight > PageProtocol.MaxPixels) renderHeight = PageProtocol.MaxPixels / renderWidth;
        return new(geometry, width, height, renderWidth, renderHeight, width / referenceWidth, height / referenceHeight);
    }
}
