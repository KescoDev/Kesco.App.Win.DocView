namespace DocView.Imaging.Contracts;

/// <summary>Явные правила представления; миниатюра исключает отдельные слои, но не уже включённое в источник содержимое.</summary>
public enum PageRenderPurpose
{
    /// <summary>Обычный просмотр страницы с отдельно сохранёнными слоями.</summary>
    Page,
    /// <summary>Только основное содержимое; отдельные слои пропускаются до декодирования.</summary>
    Thumbnail
}

/// <summary>Ограниченный запрос отрисовки только между файловым адаптером и его собственным процессом декодера.</summary>
/// <remarks>PageIndex is zero-based; rotation is clockwise quarter turns. FilePath is never logged.
/// Optional expected size/format and positive expected page count revalidate an authorized catalog's file facts.
/// These checks do not claim a cryptographic content checksum; zero expected pages means unknown.
/// SourceCodePage is an explicit Wang text profile; null means unknown and never infers process encoding.</remarks>
public sealed record PageRequest(string FilePath, int PageIndex, int MaxWidth, int MaxHeight, int QuarterTurns = 0,
    long? ExpectedBytes = null, string? ExpectedFormat = null, int ExpectedPages = 0, PageRenderRegion? Region = null, bool ProbeOnly = false,
    NativePixelColor Color = NativePixelColor.Preserve, int? SourceCodePage = null, PageRenderPurpose Purpose = PageRenderPurpose.Page);

/// <summary>Обрезка от левого верхнего угла в исходных координатах и отражения исходных осей после нормализации собственной ориентации файла.</summary>
/// <remarks>TIFF uses integral pixels, PDF native points. QuarterTurns in PageRequest follows these flips.
/// This is display geometry only; it never rewrites a source file or proves conversion/save fidelity.</remarks>
public sealed record PageRenderRegion(double X, double Y, double Width, double Height, bool FlipX = false, bool FlipY = false)
{
    /// <summary>Отклоняет неконечную и выходящую за страницу геометрию до выборки декодера и настройки системной видимой области.</summary>
    public void ValidateWithin(double sourceWidth, double sourceHeight, bool integralPixels)
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) || !double.IsFinite(Height) ||
            X < 0 || Y < 0 || Width <= 0 || Height <= 0 || X + Width > sourceWidth || Y + Height > sourceHeight ||
            integralPixels && (X != Math.Truncate(X) || Y != Math.Truncate(Y) || Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid native render crop.");
    }
}

/// <summary>Заголовок ответа перед плотно упакованными непрозрачными пикселями BGRA32; ошибки содержат постоянный код, а не текст кодека.</summary>
public sealed record PageReply(int PageCount, int Width, int Height, int ByteCount, string? Error, long DecodeMilliseconds,
    PageFileStamp? SourceStamp = null, StampPageView? StampView = null, PreviewAccelerationOutcome Acceleration = PreviewAccelerationOutcome.NotAttempted,
    TiffRequestDiagnostics? TiffDiagnostics = null)
{
    /// <summary>Восстановление отображения заменило отсутствующие блоки TIFF белым; это не точность источника и сохранения.</summary>
    public bool HasMissingRasterBlocks { get; init; }
    /// <summary>Подтверждение рабочего процесса не допускает старый кадр со слоями в кэш миниатюр.</summary>
    public PageRenderPurpose Purpose { get; init; }
    /// <summary>Фактические размеры источника данной отрисовки, не выведенные из растровой сетки штампа.</summary>
    public RenderSourceGeometry? SourceGeometry { get; init; }
    /// <summary>Дополнительная техническая подробность ошибки; старые рабочие процессы могут её не передавать. Не содержит пикселей и содержимого.</summary>
    public PageFailureDiagnostic? Failure { get; init; }
    /// <summary>Необязательные время и счётчики кодека только PDF, без имён файлов и данных документа.</summary>
    public PdfPageDiagnostics? PdfDiagnostics { get; init; }
}

/// <summary>Один ограниченный кадр просмотра; Pixels переходит во владение вызывающей стороны, которая не должна менять общие данные интерфейса.</summary>
/// <remarks>Contains a display rendition only. Original files, annotations and document contents are never rewritten.</remarks>
public sealed record PageFrame(int PageCount, int Width, int Height, byte[] Pixels, long DecodeMilliseconds,
    PageSourceEvidence? SourceEvidence = null, StampPageView? StampView = null)
{
    /// <summary>Постоянное предупреждение отображения, включая кэшированные и производные кадры; не даёт полномочий сохранения средствами формата.</summary>
    public bool HasMissingRasterBlocks { get; init; }
    /// <summary>Аннулирование изображения только для отображения, назначаемое после отрисовки источника; не записывается в базовые пиксели и миниатюры.</summary>
    public bool IsAnnulled { get; init; }
    /// <summary>Фактические правила слоёв, сохраняемые при передаче и в кэшах отображения.</summary>
    public PageRenderPurpose Purpose { get; init; }
    /// <summary>Геометрия страницы в исходных единицах, связанная с пикселями; не полномочия и не подтверждение кэша.</summary>
    public RenderSourceGeometry? SourceGeometry { get; init; }
    /// <summary>Фактические открытия документа и страниц PDF и время растра данного кадра; потребители кэша их не повторяют.</summary>
    public PdfPageDiagnostics? PdfDiagnostics { get; init; }
}

/// <summary>Ориентированные пиксели TIFF или пункты PDF до запрошенного поворота просмотра, без путей и дескрипторов.</summary>
public sealed record RenderSourceGeometry(double Width, double Height, string Space, int PageIndex, int QuarterTurns)
{
    /// <summary>Отклоняет повреждённую геометрию на межпроцессной границе без выделения памяти исходного размера.</summary>
    public void Validate()
    {
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 || Width > 200000 || Height > 200000 ||
            Space is not ("Pixels" or "PdfPoints") || PageIndex < 0 || QuarterTurns is < 0 or > 3 ||
            Space == "Pixels" && (Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid source render geometry.");
    }
}

/// <summary>Подтверждение файла через дескриптор чтения для повторного использования кэша; метаданные, а не криптографическая контрольная сумма содержимого.</summary>
public sealed record PageFileStamp(long Bytes, long CreationUtcTicks, long LastWriteUtcTicks)
{
    /// <summary>Признак осмысленности всех полей подтверждения; неизвестные даты не разрешают попадание в кэш.</summary>
    public bool IsValid => Bytes > 0 && CreationUtcTicks > 0 && CreationUtcTicks <= DateTime.MaxValue.Ticks &&
        LastWriteUtcTicks > 0 && LastWriteUtcTicks <= DateTime.MaxValue.Ticks;
}
/// <summary>Непрозрачный идентификатор копии адаптера и метаданные файла, проверенные рабочим процессом; имя файла не попадает в состояние представления.</summary>
public sealed record PageSourceEvidence(Guid CopyId, PageFileStamp Stamp);

/// <summary>Общие ограничения пакетов и памяти, проверяемые с обеих сторон границы процесса декодера.</summary>
public static class PageProtocol
{
    /// <summary>Максимальный размер заголовка JSON UTF-8; двоичные пиксели следуют отдельно.</summary>
    public const int MaxHeaderBytes = 8192;
    /// <summary>Максимальный размер просмотра по любой оси.</summary>
    public const int MaxDimension = 4096;
    /// <summary>Не более четырёх миллионов пикселей отображения независимо от размеров исходного документа.</summary>
    public const int MaxPixels = 4_000_000;
    /// <summary>Отклоняет чрезмерные размеры и неверные страницу и поворот до открытия файла.</summary>
    public static void Validate(PageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 || request.PageIndex < 0 ||
            request.MaxWidth is < 1 or > MaxDimension || request.MaxHeight is < 1 or > MaxDimension ||
            request.QuarterTurns is < 0 or > 3 || request.ExpectedBytes is <= 0 || request.ExpectedPages < 0 ||
            request.ExpectedFormat is { } format && !NativeSourceFormat.IsSupported(format) || !Enum.IsDefined(request.Color) || !Enum.IsDefined(request.Purpose) || request.SourceCodePage is <= 0)
            throw new ArgumentException("Invalid render request.");
        request.Region?.ValidateWithin(double.MaxValue, double.MaxValue, integralPixels: false);
    }

    /// <summary>Вписывает представление без превышения размеров и числа пикселей, сохраняя пропорции источника.</summary>
    public static (int Width, int Height) Fit(double width, double height, int maxWidth, int maxHeight)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid page dimensions.");
        double scale = Math.Min(Math.Min(maxWidth / width, maxHeight / height), Math.Sqrt(MaxPixels / width / height));
        return (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
    }
}
