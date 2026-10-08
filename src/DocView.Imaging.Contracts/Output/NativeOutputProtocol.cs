namespace DocView.Imaging.Contracts;

/// <summary>Private bounded output header; enclosing provider reserves the exclusive output before worker dispatch.</summary>
public sealed record NativeOutputBegin(string OutputPath, int SourceCount, int PageCount, long MaximumBytes, string Format = "PDF",
    int AnnotationCount = 0, int? SourceCodePage = null, int? FirstSaveUnixSeconds = null)
{
    /// <summary>Bounded original archive mark, independent of page layers and authorization.</summary>
    public NativeArchiveReleaseMark? ReleaseMark { get; init; }
}

/// <summary>Versioned Begin/Source/Pages/Finish input frame, never a whole-document/raster payload.</summary>
/// <remarks>Only Begin carries header, Source carries one descriptor, Pages carries a bounded ordered batch;
/// Annotation carries one captured retained/new mark after ordered page batches. Other payload fields must
/// be null. Position is the exact source/page offset, annotation's page position or final page count. EOF after
/// Finish is mandatory before any native output work. Input v3 adds bounded annotation edits to v2 colour;
/// native metadata replies retain their shared v1. Values/paths stay private, never diagnostic state.</remarks>
public sealed record NativeOutputInput(string Kind, int Position = 0, NativeOutputBegin? Begin = null,
    NativeOutputSource? Source = null, NativeOutputPage[]? Pages = null, NativeAnnotationEdit? Annotation = null, int Version = 3);

/// <summary>Private framing/admission bounds for native PDF/TIFF output, separate from Application save authority.</summary>
public static class NativeOutputProtocol
{
    /// <summary>One source/page-batch JSON frame, including escaped paths and explicit bounded removals.</summary>
    public const int MaximumFrameBytes = 128 * 1024;
    /// <summary>One annotation can include escaped 64000-character text; never a whole-page mark array.</summary>
    public const int MaximumAnnotationFrameBytes = AnnotationInspectionProtocol.MaximumReplyBytes;
    /// <summary>Whole retained edit count; separately bounded by 4096/page and eight million decoded characters.</summary>
    public const int MaximumAnnotationEdits = 65536;
    /// <summary>Maximum header source descriptors; no unbounded native document/guard ownership.</summary>
    public const int MaximumSources = 16;
    /// <summary>Maximum ordered included-page intents in one frame; byte limit can require a smaller batch.</summary>
    public const int MaximumBatchPages = 128;
    /// <summary>Aggregate explicit layer-removal metadata; output Remove needs no eager original-ordinal list.</summary>
    public const int MaximumRemovedOrdinals = 65536;

    /// <summary>Validates header admission before allocating input graph/native/output resources.</summary>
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

    /// <summary>Rejects ambiguous union payloads and unbounded page arrays before retaining an input frame.</summary>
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
