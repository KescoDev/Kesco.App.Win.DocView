namespace DocView.Imaging.Contracts;

/// <summary>Private bounded output header; enclosing provider reserves the exclusive output before worker dispatch.</summary>
public sealed record NativeOutputBegin(string OutputPath, int SourceCount, int PageCount, long MaximumBytes, string Format = "PDF",
    int AnnotationCount = 0, int? SourceCodePage = null, int? FirstSaveUnixSeconds = null)
{
    /// <summary>Bounded original archive mark, independent of page layers and authorization.</summary>
    public NativeArchiveReleaseMark? ReleaseMark { get; init; }
    /// <summary>Separate bounded page/stamp binary-stream counts; zero preserves ordinary output framing.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int OverlayPageCount { get; init; }
    /// <summary>Total sequential external stamp appearances.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int OverlayStampCount { get; init; }
    /// <summary>Declared total encoded raw appearance bytes, never JSON/base64.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public long OverlayEncodedBytes { get; init; }
}

/// <summary>Versioned Begin/Source/Pages/Finish input frame, never a whole-document/raster payload.</summary>
/// <remarks>Only Begin carries header, Source carries one descriptor, Pages carries a bounded ordered batch;
/// Annotation carries one captured retained/new mark after ordered page batches. Other payload fields must
/// be null. Position is the exact source/page offset, annotation's page position or final page count. EOF after
/// Finish is mandatory before any native output work. Input v3 adds bounded annotation edits to v2 colour;
/// native metadata replies retain their shared v1. Values/paths stay private, never diagnostic state.</remarks>
public sealed record NativeOutputInput(string Kind, int Position = 0, NativeOutputBegin? Begin = null,
    NativeOutputSource? Source = null, NativeOutputPage[]? Pages = null, NativeAnnotationEdit? Annotation = null, int Version = 3,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] NativeExternalPageOverlayHeader? Overlay = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] StampCompositionLayerHeader? Stamp = null);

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
    /// <summary>Whole-request external appearance budget; retained by the caller and worker only through preparation/drain.</summary>
    public const long MaximumOverlayEncodedBytes = 64L * 1024 * 1024;
    /// <summary>Whole-request external stamp metadata bound, independent of document page count.</summary>
    public const int MaximumOverlayStamps = 65536;

    /// <summary>Validates header admission before allocating input graph/native/output resources.</summary>
    public static void Validate(NativeOutputBegin begin)
    {
        ArgumentNullException.ThrowIfNull(begin);
        begin.ReleaseMark?.Validate();
        if (string.IsNullOrWhiteSpace(begin.OutputPath) || begin.OutputPath.Length > 2048 || !Path.IsPathFullyQualified(begin.OutputPath) ||
            begin.SourceCount is < 1 or > MaximumSources || begin.PageCount is < 1 or > SourcePreparationProtocol.MaximumPages ||
            begin.Format == "TIF" && begin.PageCount > short.MaxValue ||
            begin.MaximumBytes is < 1 or > SourcePreparationProtocol.MaximumSourceBytes || begin.Format is not ("PDF" or "TIF") ||
            begin.AnnotationCount is < 0 or > MaximumAnnotationEdits || begin.SourceCodePage is <= 0 || begin.FirstSaveUnixSeconds is <= 0 ||
            begin.OverlayPageCount < 0 || begin.OverlayPageCount > begin.PageCount || begin.OverlayStampCount is < 0 or > MaximumOverlayStamps ||
            begin.OverlayEncodedBytes is < 0 or > MaximumOverlayEncodedBytes ||
            begin.OverlayPageCount == 0 && (begin.OverlayStampCount != 0 || begin.OverlayEncodedBytes != 0))
            throw new ArgumentException("Invalid native output header.");
    }

    /// <summary>Rejects ambiguous union payloads and unbounded page arrays before retaining an input frame.</summary>
    public static void Validate(NativeOutputInput frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        bool external = frame.Kind is "Overlay" or "Stamp";
        if (!external && (frame.Overlay is not null || frame.Stamp is not null) || external &&
            (frame.Begin is not null || frame.Source is not null || frame.Pages is not null || frame.Annotation is not null))
            throw new InvalidDataException("Ambiguous native output overlay frame.");
        if (frame.Version != 3 || frame.Position < 0 || (frame.Kind switch
        {
            "Begin" => frame.Position != 0 || frame.Begin is null || frame.Source is not null || frame.Pages is not null || frame.Annotation is not null,
            "Source" => frame.Begin is not null || frame.Source is null || frame.Pages is not null || frame.Annotation is not null,
            "Pages" => frame.Begin is not null || frame.Source is not null || frame.Pages is null || frame.Pages.Length is < 1 or > MaximumBatchPages ||
                frame.Annotation is not null || frame.Pages.Any(page => page is null || !page.Edits.IsDefaultOrEmpty || page.ExternalOverlays is not null),
            "Annotation" => frame.Begin is not null || frame.Source is not null || frame.Pages is not null || frame.Annotation is null,
            "Finish" => frame.Begin is not null || frame.Source is not null || frame.Pages is not null || frame.Annotation is not null,
            "Overlay" => frame.Overlay is null || frame.Stamp is not null,
            "Stamp" => frame.Overlay is not null || frame.Stamp is null,
            _ => true
        })) throw new InvalidDataException("Invalid native output input frame.");
        frame.Annotation?.Validate();
        if (frame.Stamp is not null) StampCompositionProtocol.Validate(frame.Stamp);
        if (frame.Overlay is { } overlay)
        {
            new NativeExternalPageOverlays(overlay.Page, [], overlay.IsAnnulled).Validate();
            if (overlay.StampCount is < 0 or > StampCompositionProtocol.MaximumLayers || overlay.StampCount == 0 && !overlay.IsAnnulled)
                throw new InvalidDataException("Invalid native output overlay page.");
        }
    }
}
