namespace DocView.Imaging.Contracts;

/// <summary>Закрытый однократный запрос рабочей копии; пути являются доверенным вводом адаптера и не журналируются.</summary>
/// <remarks>The worker reads SourcePath only and exclusively creates PreparedPath. Expected metadata is an
/// authorized archive revision; null/zero is allowed only for a user-selected local import. No DB access.</remarks>
public sealed record SourcePreparationRequest(string SourcePath, string PreparedPath, long? ExpectedBytes = null,
    string? ExpectedFormat = null, int ExpectedPages = 0, int Version = 1);

/// <summary>Исходная область страницы PDF от левого нижнего угла, сохраняемая независимо от нормализованных границ редактирования от левого верхнего угла.</summary>
public sealed record NativePdfBox(double Left, double Bottom, double Right, double Top);

/// <summary>Исходные растровые теги для сохранения ориентации и плотности без угадывания.</summary>
/// <remarks>Unit is TIFF ResolutionUnit, including its default; null X/Y means absent or zero (unknown) density.
/// The immutable source retains its exact original tags; null never authorizes inventing physical DPI.
/// This is an inspection summary, not a complete tag/annotation rewrite contract.</remarks>
public sealed record NativeTiffPage(int RawWidth, int RawHeight, int Orientation, double? XResolution, double? YResolution, int Unit);

/// <summary>Исходные сведения локального растра, сохраняемые отдельно от нормализованных координат редактирования и выходного формата.</summary>
/// <remarks>Raw DPI may be absent independently on each axis. Orientation uses EXIF 1–8; no fallback density is
/// invented. Unknown metadata/ICC/alpha/depth remain in the original artifact, not represented by these facts.</remarks>
public sealed record NativeRasterPage(int RawWidth, int RawHeight, int Orientation, double? RawDpiX, double? RawDpiY)
{
    /// <summary>Проверяет сведения межпроцессной передачи одной страницы и их нормализованное представление до удержания артефакта и проверки слоёв.</summary>
    public void Validate(NativeEditingPage page)
    {
        new RasterEncodedPage(RawWidth, RawHeight, Orientation).Validate();
        if (page.SourcePageIndex != 0 || page.Tiff is not null || page.Pdf is not null || page.Raster != this ||
            RawDpiX is { } x && (!double.IsFinite(x) || x <= 0) || RawDpiY is { } y && (!double.IsFinite(y) || y <= 0) ||
            page.Width != (Orientation >= 5 ? RawHeight : RawWidth) || page.Height != (Orientation >= 5 ? RawWidth : RawHeight) ||
            page.DpiX != (Orientation >= 5 ? RawDpiY : RawDpiX) || page.DpiY != (Orientation >= 5 ? RawDpiX : RawDpiY))
            throw new InvalidDataException("Invalid normalized raster facts.");
    }
}

/// <summary>Исходная геометрия PDF для однократного обращения нормализации левого верхнего угла при подготовке.</summary>
/// <remarks>Null MediaBox/CropBox mean no direct page-dictionary entry, not absence of an inherited box.
/// EffectiveBox is the native inherited/default media/crop intersection before rotation. A writer must keep
/// direct-box absence separate from effective geometry and never synthesize a source entry during inspection.
/// Direct finite values may be reversed/empty; retain them raw, while EffectiveBox must have positive extents.</remarks>
public sealed record NativePdfPage(int QuarterTurns, NativePdfBox? MediaBox, NativePdfBox? CropBox, NativePdfBox EffectiveBox);

/// <summary>Одна проверенная исходная страница без байтов растра и действующих системных дескрипторов.</summary>
/// <remarks>Width/Height are normalized top-left raster/TIFF pixel or PDF point extents; raster density may be absent.
/// Exactly one format-specific facts object must be present. SourcePageIndex is stable and zero-based.</remarks>
public sealed record NativeEditingPage(int SourcePageIndex, double Width, double Height, double? DpiX, double? DpiY,
    NativeTiffPage? Tiff = null, NativePdfPage? Pdf = null, NativeRasterPage? Raster = null);

/// <summary>Ограниченный набор метаданных, окончательная квитанция рабочей копии либо безопасная конечная ошибка.</summary>
/// <remarks>Kind is Pages/Ready/Error; only Ready has the SHA256 receipt. Partial Pages never transfer file ownership.</remarks>
public sealed record SourcePreparationReply(string Kind, int PageCount, long Bytes, string Format,
    NativeEditingPage[] Pages, string? Sha256 = null, string? Error = null, int Version = 1)
{
    /// <summary>Точная независимо прочитанная заново отметка только на Ready; null для обычной подготовки и наборов страниц.</summary>
    public string? ReleaseMark { get; init; }
    /// <summary>Необязательная числовая причина Windows только на Error; не путь, сообщение и полномочие успеха.</summary>
    public int? FileFailureHResult { get; init; }
    /// <summary>Необязательная типизированная причина поддержки только при ошибках вывода Unsupported.</summary>
    public NativeOutputRefusal? OutputRefusal { get; init; }
    /// <summary>Необязательная диагностика кодека версии 1 внутри рабочего процесса только на конечном Ready.</summary>
    public TiffRequestDiagnostics? TiffDiagnostics { get; init; }
}

/// <summary>Ограничения пакетов и выделения памяти, общие для закрытого процесса подготовки и адаптера.</summary>
public static class SourcePreparationProtocol
{
    /// <summary>Максимум входного JSON; имена исходного и выходного файлов не делают передачу неограниченной.</summary>
    public const int MaximumRequestBytes = 8192;
    /// <summary>Максимум ответа метаданных, независимый от размеров исходного файла и изображения.</summary>
    public const int MaximumReplyBytes = 128 * 1024;
    /// <summary>Число страниц метаданных в ответе; без предварительных растровых буферов всего документа.</summary>
    public const int BatchPages = 128;
    /// <summary>Верхнее число страниц формата; текущий API директорий TIFF имеет отдельный меньший предел.</summary>
    public const int MaximumPages = 100000;
    /// <summary>Максимум сжатых исходных байтов рабочего артефакта, а не разрешённая память декодера.</summary>
    public const long MaximumSourceBytes = 1024L * 1024 * 1024;
    /// <summary>Отклоняет несогласованность протокола, путей и метаданных до создания файлов.</summary>
    public static void Validate(SourcePreparationRequest request)
    {
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.SourcePath) || string.IsNullOrWhiteSpace(request.PreparedPath) ||
            request.SourcePath.Length > 2048 || request.PreparedPath.Length > 2048 || !Path.IsPathFullyQualified(request.SourcePath) ||
            !Path.IsPathFullyQualified(request.PreparedPath) || string.Equals(Path.GetFullPath(request.SourcePath),
                Path.GetFullPath(request.PreparedPath), StringComparison.OrdinalIgnoreCase) ||
            request.ExpectedBytes is <= 0 or > MaximumSourceBytes || request.ExpectedPages is < 0 or > MaximumPages ||
            request.ExpectedFormat is { } format && !NativeSourceFormat.IsSupported(format)) throw new ArgumentException("Invalid source preparation request.");
    }
}
