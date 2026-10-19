using System.Collections.Immutable;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Фактические носитель принтера и печатная область в единицах 1/96 дюйма, а также растровое разрешение драйвера.</summary>
public sealed record PrintSurface(double Width, double Height, double Left, double Top,
    double PrintableWidth, double PrintableHeight, int DpiX, int DpiY)
{
    /// <summary>Отклоняет отсутствующую и противоречивую геометрию драйвера, не угадывая бумагу и непечатаемые поля.</summary>
    public bool IsValid() => new[] { Width, Height, Left, Top, PrintableWidth, PrintableHeight }.All(double.IsFinite) &&
        Width is > 0 and <= 19200 && Height is > 0 and <= 19200 && Left >= 0 && Top >= 0 &&
        PrintableWidth > 0 && PrintableHeight > 0 && Left + PrintableWidth <= Width + .1 && Top + PrintableHeight <= Height + .1 &&
        DpiX is >= 72 and <= 2400 && DpiY is >= 72 and <= 2400;
}

/// <summary>Одна фактическая зафиксированная страница после обрезки, преобразования, фильтра групп и отрисовки аннотаций и штампов.</summary>
/// <remarks>Physical size is the final cropped/rotated size, independent of the bounded raster dimensions.
/// No placeholder pixels or physical-size guess is permitted. Producer owns source handles until ReleaseAsync.</remarks>
public sealed record PrintRasterPage(Guid PageId, PageFrame Frame, double WidthMillimetres, double HeightMillimetres);

/// <summary>Граница реальной подготовки, удерживающая аудит Print, физическую отметку и источники до передачи в очередь печати.</summary>
public interface IPreparedRasterPrint : IPreparedPrint
{
    /// <summary>Точные идентификаторы выбранных страниц в зафиксированном порядке печати; до применения копий страница встречается не более одного раза.</summary>
    ImmutableArray<Guid> OrderedPageIds { get; }
    /// <summary>Отрисовывает реальное содержимое источника и выбранные аннотации и штампы с фактическим разрешением драйвера.</summary>
    ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token);
}

/// <summary>Ограниченное чтение принтера в изолированном процессе драйвера Windows, независимое от последствий печати.</summary>
public interface IPrinterCatalog
{
    /// <summary>Перечисляет установленные и подключённые очереди без изменения принтера по умолчанию и настроек очереди.</summary>
    ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token);
    /// <summary>Читает проверенные фактические бумагу, непечатаемые поля и разрешение для конкретной ориентации.</summary>
    ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token);
}
