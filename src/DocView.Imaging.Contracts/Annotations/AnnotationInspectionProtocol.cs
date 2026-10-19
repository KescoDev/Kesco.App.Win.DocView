namespace DocView.Imaging.Contracts;

/// <summary>Закрытый запрос метаданных выбранной страницы; путь, кодовая страница и исходная геометрия принадлежат адаптеру, а не вводу интерфейса.</summary>
/// <remarks>Null SourceCodePage explicitly means unknown TIFF text encoding. No inference or process-default
/// encoding is allowed. Native source resources remain in the immutable artifact; no DB authority crosses IPC.</remarks>
public sealed record AnnotationInspectionRequest(string FilePath, long ExpectedBytes, string Format, int ExpectedPages,
    NativeEditingPage Page, int? SourceCodePage, int Version = 1);

/// <summary>Переносимый прямоугольник от левого верхнего угла в исходных координатах без растровых объектов и интерфейса; null означает неизвестную геометрию.</summary>
public sealed record NativeAnnotationBounds(double X, double Y, double Width, double Height);
/// <summary>Проверенный выбор исходного шрифта в пунктах; неизвестные признаки формата остаются в исходном артефакте.</summary>
public sealed record NativeAnnotationFont(string Family, double PointSize, int Weight, bool Italic, bool Underline, bool Strikeout);
/// <summary>Метаданные оформления выбранного слоя; упакованные цвета ARGB и ширина линии в исходных единицах.</summary>
public sealed record NativeAnnotationStyle(uint PrimaryColor, uint SecondaryColor, double LineWidth, NativeAnnotationFont? Font);
/// <summary>Один исходный идентификатор слоя и ограниченные метаданные без его DIB, тега и действующих дескрипторов оформления.</summary>
/// <remarks>Ordinal identifies the layer in its immutable page artifact; returned order preserves source layering.
/// Group/IndexLabel/Text are private content and must never enter operational diagnostics. CanEdit means supported
/// metadata, not current permission. Opaque layers retain identity without invented geometry/empty text.</remarks>
public sealed record NativeAnnotationMark(int Ordinal, string Kind, NativeAnnotationBounds? Bounds = null,
    string? Group = null, string? IndexLabel = null, NativeAnnotationStyle? Style = null, string? Text = null, bool CanEdit = false);

/// <summary>Версионированные Start/Mark/Ready либо конечная безопасная Error; только полный Ready и нулевой код выхода передают результат проверки.</summary>
public sealed record AnnotationInspectionReply(string Kind, int Count, int Position, NativeAnnotationMark? Mark = null,
    bool HasOpaqueContent = false, string? Error = null, int Version = 1);

/// <summary>Ограничения выделения памяти и пакетов отложенной межпроцессной передачи аннотаций, отдельные от контрактов пикселей, вывода и сохранения.</summary>
public static class AnnotationInspectionProtocol
{
    /// <summary>Пакет JSON одной отметки включает экранированные текст и подписи, не допуская JSON размером со весь исходный документ.</summary>
    public const int MaximumReplyBytes = 512 * 1024;
    /// <summary>Слои формата одной выбранной страницы; более крупные источники остаются исходными и явно неподдерживаемыми.</summary>
    public const int MaximumMarks = 4096;
    /// <summary>Максимальный объём декодированных строк одной проверки выбранной страницы, проверяемый до выдачи метаданных.</summary>
    public const int MaximumCharacters = 8 * 1024 * 1024;
    /// <summary>Предел текста слоя, дополнительно ограниченный размером закодированного исходного тега.</summary>
    public const int MaximumTextCharacters = 64000;
    /// <summary>Предел отображаемой подписи группы и индекса; не условие доступа.</summary>
    public const int MaximumLabelCharacters = 4096;
    /// <summary>Отклоняет несогласованные зафиксированные сведения источника до любого доступа к файлам формата и ресурсам.</summary>
    public static void Validate(AnnotationInspectionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(request.Page);
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 ||
            !Path.IsPathFullyQualified(request.FilePath) || request.ExpectedBytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes ||
            !NativeSourceFormat.IsSupported(request.Format) || request.ExpectedPages is < 1 or > SourcePreparationProtocol.MaximumPages ||
            request.Page.SourcePageIndex < 0 || request.Page.SourcePageIndex >= request.ExpectedPages || request.SourceCodePage is <= 0 ||
            request.Format == "TIF" && (request.Page.Tiff is null || request.Page.Pdf is not null || request.Page.Raster is not null) ||
            request.Format == "PDF" && (request.Page.Pdf is null || request.Page.Tiff is not null || request.Page.Raster is not null) ||
            NativeSourceFormat.IsRaster(request.Format) && (request.ExpectedPages != 1 || request.Page.Raster is null))
            throw new ArgumentException("Invalid annotation inspection request.");
        request.Page.Raster?.Validate(request.Page);
    }
    /// <summary>Отклоняет неизвестные виды, чрезмерные строки и невозможную поддерживаемую геометрию до удержания межпроцессных метаданных.</summary>
    public static void Validate(NativeAnnotationMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (mark.Ordinal is < 0 or >= MaximumMarks || mark.Kind is not ("Opaque" or "Line" or "Image" or "Marker" or "Frame" or "Text" or "Note" or "Other") ||
            mark.Group?.Length > MaximumLabelCharacters || mark.IndexLabel?.Length > MaximumLabelCharacters || mark.Text?.Length > MaximumTextCharacters ||
            mark.Group?.Contains('\0') == true || mark.IndexLabel?.Contains('\0') == true || mark.Text?.Contains('\0') == true)
            throw new InvalidDataException("Invalid annotation metadata.");
        if (mark.Bounds is { } bounds && (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) || !double.IsFinite(bounds.Width) ||
            !double.IsFinite(bounds.Height) || !double.IsFinite(bounds.X + bounds.Width) || !double.IsFinite(bounds.Y + bounds.Height) || bounds.Width < 0 || bounds.Height < 0))
            throw new InvalidDataException("Invalid annotation geometry.");
        if (mark.Style is { } style)
        {
            if (!double.IsFinite(style.LineWidth) || style.LineWidth < 0) throw new InvalidDataException("Invalid annotation style.");
            if (style.Font is { } font && (string.IsNullOrEmpty(font.Family) || font.Family.Length > 256 || font.Family.Contains('\0') ||
                !double.IsFinite(font.PointSize) || font.PointSize is <= 0 or > 4096 || font.Weight is < 0 or > 1000))
                throw new InvalidDataException("Invalid annotation font.");
        }
        if (mark.CanEdit && (mark.Kind is not ("Marker" or "Frame" or "Text" or "Note") || mark.Bounds is not { Width: > 0, Height: > 0 } ||
            mark.Style is null || mark.Kind is "Text" or "Note" && (mark.Text is null || mark.Style.Font is null)))
            throw new InvalidDataException("Incomplete supported annotation.");
    }
    /// <summary>Осторожный учёт декодированного содержимого, общий для отправителя и получателя без записи фактических значений в журнал.</summary>
    public static int Characters(NativeAnnotationMark mark) => (mark.Group?.Length ?? 0) + (mark.IndexLabel?.Length ?? 0) +
        (mark.Text?.Length ?? 0) + (mark.Style?.Font?.Family.Length ?? 0);
}
