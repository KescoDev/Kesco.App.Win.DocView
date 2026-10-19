namespace DocView.Imaging.Contracts;

/// <summary>Закрытый ограниченный заголовок вывода; внешний поставщик резервирует исключительный результат до отправки рабочему процессу.</summary>
public sealed record NativeOutputBegin(string OutputPath, int SourceCount, int PageCount, long MaximumBytes, string Format = "PDF",
    int AnnotationCount = 0, int? SourceCodePage = null, int? FirstSaveUnixSeconds = null)
{
    /// <summary>Ограниченная исходная архивная отметка, независимая от слоёв страницы и полномочий.</summary>
    public NativeArchiveReleaseMark? ReleaseMark { get; init; }
}

/// <summary>Версионированный пакет ввода Begin/Source/Pages/Finish, а не данные всего документа и растра.</summary>
/// <remarks>Only Begin carries header, Source carries one descriptor, Pages carries a bounded ordered batch;
/// Annotation carries one captured retained/new mark after ordered page batches. Other payload fields must
/// be null. Position is the exact source/page offset, annotation's page position or final page count. EOF after
/// Finish is mandatory before any native output work. Input v3 adds bounded annotation edits to v2 colour;
/// native metadata replies retain their shared v1. Values/paths stay private, never diagnostic state.</remarks>
public sealed record NativeOutputInput(string Kind, int Position = 0, NativeOutputBegin? Begin = null,
    NativeOutputSource? Source = null, NativeOutputPage[]? Pages = null, NativeAnnotationEdit? Annotation = null, int Version = 3);

/// <summary>Закрытые ограничения пакетов и допуска вывода PDF/TIFF средствами формата, отдельные от полномочий сохранения слоя приложения.</summary>
public static class NativeOutputProtocol
{
    /// <summary>Один пакет JSON источника или набора страниц, включая экранированные пути и явные ограниченные удаления.</summary>
    public const int MaximumFrameBytes = 128 * 1024;
    /// <summary>Одна аннотация может включать экранированный текст до 64000 символов; не массив отметок всей страницы.</summary>
    public const int MaximumAnnotationFrameBytes = AnnotationInspectionProtocol.MaximumReplyBytes;
    /// <summary>Полное число удерживаемых правок, отдельно ограниченное 4096 на страницу и восемью миллионами декодированных символов.</summary>
    public const int MaximumAnnotationEdits = 65536;
    /// <summary>Максимум описаний источников заголовка; владение документами формата и защитными объектами ограничено.</summary>
    public const int MaximumSources = 16;
    /// <summary>Максимум упорядоченных намерений включённых страниц в пакете; предел байтов может потребовать меньший набор.</summary>
    public const int MaximumBatchPages = 128;
    /// <summary>Общий объём явных метаданных удаления слоёв; Remove не требует заранее загруженного списка исходных порядковых номеров.</summary>
    public const int MaximumRemovedOrdinals = 65536;

    /// <summary>Проверяет допуск заголовка до выделения ресурсов входного графа, неуправляемого кода и вывода.</summary>
    public static void Validate(NativeOutputBegin begin)
    {
        ArgumentNullException.ThrowIfNull(begin);
        begin.ReleaseMark?.Validate();
        if (string.IsNullOrWhiteSpace(begin.OutputPath) || begin.OutputPath.Length > 2048 || !Path.IsPathFullyQualified(begin.OutputPath) ||
            begin.SourceCount is < 1 or > MaximumSources || begin.PageCount is < 1 or > SourcePreparationProtocol.MaximumPages ||
            begin.Format == "TIF" && begin.PageCount > short.MaxValue ||
            begin.MaximumBytes is < 1 or > SourcePreparationProtocol.MaximumSourceBytes || begin.Format is not ("PDF" or "TIF") ||
            begin.AnnotationCount is < 0 or > MaximumAnnotationEdits || begin.SourceCodePage is <= 0 || begin.FirstSaveUnixSeconds is <= 0)
            throw new ArgumentException("Invalid native output header.");
    }

    /// <summary>Отклоняет неоднозначные данные вариантов и чрезмерные массивы страниц до удержания входного пакета.</summary>
    public static void Validate(NativeOutputInput frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Version != 3 || frame.Position < 0 || (frame.Kind switch
        {
            "Begin" => frame.Position != 0 || frame.Begin is null || frame.Source is not null || frame.Pages is not null || frame.Annotation is not null,
            "Source" => frame.Begin is not null || frame.Source is null || frame.Pages is not null || frame.Annotation is not null,
            "Pages" => frame.Begin is not null || frame.Source is not null || frame.Pages is null || frame.Pages.Length is < 1 or > MaximumBatchPages ||
                frame.Annotation is not null || frame.Pages.Any(page => page is null || !page.Edits.IsDefaultOrEmpty),
            "Annotation" => frame.Begin is not null || frame.Source is not null || frame.Pages is not null || frame.Annotation is null,
            "Finish" => frame.Begin is not null || frame.Source is not null || frame.Pages is not null || frame.Annotation is not null,
            _ => true
        })) throw new InvalidDataException("Invalid native output input frame.");
        frame.Annotation?.Validate();
    }
}
