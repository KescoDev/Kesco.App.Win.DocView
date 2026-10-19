using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Обратимо переводит пользовательские координаты PDF в подготовленные координаты уже повёрнутой страницы от левого верхнего угла.</summary>
/// <remarks>Used by native annotation inspection and the future writer, never by Domain or a UI.
/// Matches PDFium's MediaBox/CropBox intersection and page rotation; no device-pixel rounding,
/// inferred scaling, raster buffers or native resource ownership. Unsupported box semantics stay opaque.</remarks>
internal sealed class PdfSourceGeometry
{
    private readonly NativePdfBox visible;
    private readonly int turns;

    private PdfSourceGeometry(NativePdfBox visible, int turns) { this.visible = visible; this.turns = turns; }

    /// <summary>Принимает только зафиксированную геометрию, чьи нормализованные границы совпадают с размерами страницы библиотеки.</summary>
    public static PdfSourceGeometry? TryCreate(NativeEditingPage page)
    {
        if (page.Pdf is not { } pdf || pdf.QuarterTurns is < 0 or > 3 || pdf.EffectiveBox is not { } box || !Valid(box) ||
            pdf.MediaBox is { } media && !Finite(media) || pdf.CropBox is { } crop && !Finite(crop)) return null;
        double width = box.Right - box.Left, height = box.Top - box.Bottom;
        if (pdf.QuarterTurns % 2 != 0) (width, height) = (height, width);
        if (!NearlyEqual(width, page.Width) || !NearlyEqual(height, page.Height)) return null;
        return new(box, pdf.QuarterTurns);
    }

    /// <summary>Нормализует исходный прямоугольник без отсечения метаданных вне страницы и изменения дробных пунктов.</summary>
    public NativeAnnotationBounds? Normalize(double left, double bottom, double right, double top)
    {
        if (!Valid(new(left, bottom, right, top), allowEmpty: true)) return null;
        var first = Forward(left, top); var opposite = Forward(right, bottom);
        double x = Math.Min(first.X, opposite.X), y = Math.Min(first.Y, opposite.Y);
        double width = Math.Abs(opposite.X - first.X), height = Math.Abs(opposite.Y - first.Y);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height) ||
            !double.IsFinite(x + width) || !double.IsFinite(y + height)) return null;
        return new(x, y, width, height);
    }

    /// <summary>Отменяет ровно исходную нормализацию страницы; обрезка и поворот редактора являются отдельным последующим преобразованием.</summary>
    public NativePdfBox Denormalize(NativeAnnotationBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) || !double.IsFinite(bounds.Width) ||
            !double.IsFinite(bounds.Height) || bounds.Width < 0 || bounds.Height < 0 ||
            !double.IsFinite(bounds.X + bounds.Width) || !double.IsFinite(bounds.Y + bounds.Height))
            throw new ArgumentException("Invalid PDF annotation geometry.");
        var first = Inverse(bounds.X, bounds.Y); var opposite = Inverse(bounds.X + bounds.Width, bounds.Y + bounds.Height);
        var box = new NativePdfBox(Math.Min(first.X, opposite.X), Math.Min(first.Y, opposite.Y),
            Math.Max(first.X, opposite.X), Math.Max(first.Y, opposite.Y));
        if (!Valid(box, allowEmpty: true)) throw new ArgumentException("Unrepresentable PDF annotation geometry.");
        return box;
    }

    /// <summary>Повторяет вычитание областей PDFium с одинарной точностью без принятия угаданного масштаба единиц страницы.</summary>
    internal static bool NearlyEqual(double left, double right) => double.IsFinite(right) && right > 0 &&
        Math.Abs(left - right) <= Math.Max(0.001, Math.Max(Math.Abs(left), Math.Abs(right)) * 0.000001);

    /// <summary>Однократно преобразует исходное содержимое в обрезанную и отражённую область от левого нижнего угла без последующих четвертей оборота редактора.</summary>
    internal (double A, double B, double C, double D, double E, double F) CanonicalCrop(PageRenderRegion crop)
    {
        var matrix = turns switch
        {
            0 => (A: 1d, B: 0d, C: 0d, D: -1d, E: -visible.Left, F: visible.Top),
            1 => (A: 0d, B: 1d, C: 1d, D: 0d, E: -visible.Bottom, F: -visible.Left),
            2 => (A: -1d, B: 0d, C: 0d, D: 1d, E: visible.Right, F: -visible.Bottom),
            _ => (A: 0d, B: -1d, C: -1d, D: 0d, E: visible.Top, F: visible.Right)
        };
        matrix.E -= crop.X; matrix.F -= crop.Y;
        if (crop.FlipX) { matrix.A = -matrix.A; matrix.C = -matrix.C; matrix.E = crop.Width - matrix.E; }
        if (crop.FlipY) { matrix.B = -matrix.B; matrix.D = -matrix.D; matrix.F = crop.Height - matrix.F; }
        // Координаты вывода PDF направлены вверх, нормализованные координаты редактора — вниз.
        matrix.B = -matrix.B; matrix.D = -matrix.D; matrix.F = crop.Height - matrix.F;
        return matrix;
    }

    private static bool Valid(NativePdfBox box, bool allowEmpty = false) => double.IsFinite(box.Left) &&
        double.IsFinite(box.Bottom) && double.IsFinite(box.Right) && double.IsFinite(box.Top) &&
        double.IsFinite(box.Right - box.Left) && double.IsFinite(box.Top - box.Bottom) &&
        (allowEmpty ? box.Right >= box.Left && box.Top >= box.Bottom : box.Right > box.Left && box.Top > box.Bottom);

    /// <summary>Прямые области словаря сохраняют обратные и пустые исходные значения; нормализуется только фактическая геометрия.</summary>
    private static bool Finite(NativePdfBox box) => double.IsFinite(box.Left) && double.IsFinite(box.Bottom) &&
        double.IsFinite(box.Right) && double.IsFinite(box.Top);

    /// <summary>Преобразует координаты от левого нижнего угла в левый верхний, затем применяет существующий поворот формата по часовой стрелке.</summary>
    private (double X, double Y) Forward(double nativeX, double nativeY)
    {
        double x = nativeX - visible.Left, y = visible.Top - nativeY;
        double width = visible.Right - visible.Left, height = visible.Top - visible.Bottom;
        return turns switch { 0 => (x, y), 1 => (height - y, x), 2 => (width - x, height - y), _ => (y, width - x) };
    }

    /// <summary>Возвращает исходные пункты пользовательских координат для операций вывода формата только с метаданными.</summary>
    private (double X, double Y) Inverse(double normalizedX, double normalizedY)
    {
        double width = visible.Right - visible.Left, height = visible.Top - visible.Bottom;
        var point = turns switch
        {
            0 => (X: normalizedX, Y: normalizedY),
            1 => (X: normalizedY, Y: height - normalizedX),
            2 => (X: width - normalizedX, Y: height - normalizedY),
            _ => (X: width - normalizedY, Y: normalizedX)
        };
        return (point.X + visible.Left, visible.Top - point.Y);
    }

    /// <summary>Размещает локальное оформление от левого нижнего угла, сохраняя зафиксированное относительное направление при повороте страницы формата.</summary>
    internal (double A, double B, double C, double D, double E, double F) PlaceAppearance(NativeAnnotationBounds bounds, int clockwiseQuarterTurns)
    {
        if (clockwiseQuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(clockwiseQuarterTurns));
        double width = clockwiseQuarterTurns % 2 == 0 ? bounds.Width : bounds.Height;
        double height = clockwiseQuarterTurns % 2 == 0 ? bounds.Height : bounds.Width;
        (double X, double Y) Map(double localX, double localY)
        {
            double topY = height - localY;
            var point = clockwiseQuarterTurns switch
            {
                1 => (X: height - topY, Y: localX),
                2 => (X: width - localX, Y: height - topY),
                3 => (X: topY, Y: width - localX),
                _ => (X: localX, Y: topY)
            };
            return Inverse(bounds.X + point.X, bounds.Y + point.Y);
        }
        var origin = Map(0, 0); var x = Map(1, 0); var y = Map(0, 1);
        return (x.X - origin.X, x.Y - origin.Y, y.X - origin.X, y.Y - origin.Y, origin.X, origin.Y);
    }
}
