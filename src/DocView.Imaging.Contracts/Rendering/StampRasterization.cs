namespace DocView.Imaging.Contracts;

/// <summary>Исходные координаты страницы для сохранённой геометрии штампа до сохранённого поворота и поворота просмотра.</summary>
/// <remarks>TIFF uses native pixel dimensions and physical density. PDF uses the legacy integer raster grid,
/// with 200 DPI reduced for pages longer than 24 inches, never PDF points or viewport pixels. The producer must explicitly resolve
/// this space from actual source metadata; the compositor must not guess missing density.</remarks>
public sealed record StampPageSpace(int Width, int Height, double DpiX, double DpiY);

/// <summary>Подтверждение исходных координат из той же отрисовки для правильного размещения сохранённых наложений БД.</summary>
/// <remarks>Optional when native source-space parity is unknown. Not file/content authority or cache evidence;
/// producer owns exact mapping through crop/flip/rotation. Ordinary viewing must not invent missing stamp metadata.</remarks>
public sealed record StampPageView(StampPageSpace Page, AnnotationRasterTransform PageToFrame, int PageIndex, int QuarterTurns)
{
    /// <summary>Отклоняет неверную необязательную геометрию с обеих сторон передачи без выделения пикселей страницы исходного размера.</summary>
    public void Validate()
    {
        if (Page is not { Width: > 0, Height: > 0 } page || !double.IsFinite(page.DpiX) || !double.IsFinite(page.DpiY) ||
            page.DpiX <= 0 || page.DpiY <= 0 || PageIndex < 0 || QuarterTurns is < 0 or > 3)
            throw new ArgumentException("Invalid stamp source geometry.");
        PageToFrame.Validate();
    }
}

/// <summary>Сохранённое размещение одной страницы в координатах сохранённого поворота по часовой стрелке, а не независимых от устройства единицах WPF.</summary>
/// <remarks>Zoom is not a rendering input: the verified legacy RawStamp/DrawStamps path ignores it. Keep its
/// original DB value in the application signature revision. Saved page rotation and actual stamp angle differ.</remarks>
public sealed record StampPlacement(int X, int Y, int SavedPageRotation, int StampRotation);

/// <summary>Одно неизменное заимствованное изображение штампа и его аффинное преобразование краёв битмапа в исходную страницу.</summary>
/// <remarks>Producer owns image memory until the sequential consumer advances. No bitmap copy is required
/// for page/stamp rotation. Ordering belongs to the producer (persisted identity order for existing DB layers).</remarks>
public sealed record StampRasterLayer(AnnotationRasterImage Image, AnnotationRasterTransform BitmapToPage);

/// <summary>Композиция наложений внутри рабочего процесса, независимая от средств рабочего интерфейса, подписания и полномочий сохранения.</summary>
public interface IStampRasterizer
{
    /// <summary>Рисует упорядоченные заимствованные пиксели штампов прямо в единственную исключительную непрозрачную цель BGRA.</summary>
    /// <remarks>The caller owns the base frame and must discard it on failure/cancellation. No layer/native
    /// handle is retained; enumeration is sequential. CPU/native work runs only in the parent's bounded worker
    /// process. The producer composes source crop/rotation/flip once in pageToFrame; no implicit transforms.</remarks>
    void Draw(PageFrame frame, AnnotationRasterTransform pageToFrame, IEnumerable<StampRasterLayer> layers, CancellationToken token);
}
