namespace DocView.Imaging.Contracts;

/// <summary>Explicit rendition policy; thumbnail excludes separate layers, never baked-in source content.</summary>
public enum PageRenderPurpose
{
    /// <summary>Normal page preview, including separately stored layers.</summary>
    Page,
    /// <summary>Base content only; separate layers are skipped before decoding.</summary>
    Thumbnail
}

/// <summary>Bounded render request passed only between the file adapter and its owned decoder process.</summary>
/// <remarks>PageIndex is zero-based; rotation is clockwise quarter turns. FilePath is never logged.
/// Optional expected size/format and positive expected page count revalidate an authorized catalog's file facts.
/// These checks do not claim a cryptographic content checksum; zero expected pages means unknown.
/// SourceCodePage is an explicit Wang text profile; null means unknown and never infers process encoding.</remarks>
public sealed record PageRequest(string FilePath, int PageIndex, int MaxWidth, int MaxHeight, int QuarterTurns = 0,
    long? ExpectedBytes = null, string? ExpectedFormat = null, int ExpectedPages = 0, PageRenderRegion? Region = null, bool ProbeOnly = false,
    NativePixelColor Color = NativePixelColor.Preserve, int? SourceCodePage = null, PageRenderPurpose Purpose = PageRenderPurpose.Page,
    SourceSnapshotReference? Snapshot = null);

/// <summary>Native top-left crop and original-axis flips, normalized after the file's own orientation.</summary>
/// <remarks>TIFF uses integral pixels, PDF native points. QuarterTurns in PageRequest follows these flips.
/// This is display geometry only; it never rewrites a source file or proves conversion/save fidelity.</remarks>
public sealed record PageRenderRegion(double X, double Y, double Width, double Height, bool FlipX = false, bool FlipY = false)
{
    /// <summary>Rejects nonfinite/out-of-page geometry before decoder sampling or native viewport setup.</summary>
    public void ValidateWithin(double sourceWidth, double sourceHeight, bool integralPixels)
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) || !double.IsFinite(Height) ||
            X < 0 || Y < 0 || Width <= 0 || Height <= 0 || X + Width > sourceWidth || Y + Height > sourceHeight ||
            integralPixels && (X != Math.Truncate(X) || Y != Math.Truncate(Y) || Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid native render crop.");
    }
}

/// <summary>Response header preceding tightly packed opaque BGRA32 pixels; errors contain a stable code, never codec text.</summary>
public sealed record PageReply(int PageCount, int Width, int Height, int ByteCount, string? Error, long DecodeMilliseconds,
    PageFileStamp? SourceStamp = null, StampPageView? StampView = null, PreviewAccelerationOutcome Acceleration = PreviewAccelerationOutcome.NotAttempted,
    TiffRequestDiagnostics? TiffDiagnostics = null)
{
    /// <summary>Mandatory acknowledgement for snapshot requests; prevents accepting an older path-only worker.</summary>
    public Guid SourceGeneration { get; init; }
    /// <summary>Display recovery replaced absent TIFF blocks with white; this is not source/save fidelity.</summary>
    public bool HasMissingRasterBlocks { get; init; }
    /// <summary>Worker acknowledgement prevents an older layered frame entering thumbnail cache.</summary>
    public PageRenderPurpose Purpose { get; init; }
    /// <summary>Actual source dimensions from this render; never inferred from the stamp raster grid.</summary>
    public RenderSourceGeometry? SourceGeometry { get; init; }
    /// <summary>Additive technical error detail; older workers may omit it. Never carries pixel/content data.</summary>
    public PageFailureDiagnostic? Failure { get; init; }
    /// <summary>Optional PDF-only codec timings/counters; no filenames or document data.</summary>
    public PdfPageDiagnostics? PdfDiagnostics { get; init; }
}

/// <summary>One bounded preview frame; ownership of Pixels transfers to the caller, which must not mutate shared UI data.</summary>
/// <remarks>Contains a display rendition only. Original files, annotations and document contents are never rewritten.</remarks>
public sealed record PageFrame(int PageCount, int Width, int Height, byte[] Pixels, long DecodeMilliseconds,
    PageSourceEvidence? SourceEvidence = null, StampPageView? StampView = null)
{
    /// <summary>Admitted source generation; stamped by the owning adapter, independent of file timestamps.</summary>
    public Guid SourceGeneration { get; init; }
    /// <summary>Persistent display warning, including cached/derived frames; never grants native save authority.</summary>
    public bool HasMissingRasterBlocks { get; init; }
    /// <summary>Display-only image annulment, assigned after source rendering; never persisted into base pixels or thumbnails.</summary>
    public bool IsAnnulled { get; init; }
    /// <summary>Actual layer policy, retained across transport and display caches.</summary>
    public PageRenderPurpose Purpose { get; init; }
    /// <summary>Source-native page geometry associated with these pixels, not authority or cache evidence.</summary>
    public RenderSourceGeometry? SourceGeometry { get; init; }
    /// <summary>Actual PDF document/page opens and raster time for this decoded frame; cache borrowers do not repeat them.</summary>
    public PdfPageDiagnostics? PdfDiagnostics { get; init; }
}

/// <summary>Oriented TIFF pixels or PDF points before the requested view rotation; no paths or handles.</summary>
public sealed record RenderSourceGeometry(double Width, double Height, string Space, int PageIndex, int QuarterTurns)
{
    /// <summary>Rejects corrupt geometry at the IPC boundary without native-size allocations.</summary>
    public void Validate()
    {
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 || Width > 200000 || Height > 200000 ||
            Space is not ("Pixels" or "PdfPoints") || PageIndex < 0 || QuarterTurns is < 0 or > 3 ||
            Space == "Pixels" && (Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid source render geometry.");
    }
}

/// <summary>Read-handle file evidence for cache reuse; it is metadata, not a cryptographic content checksum.</summary>
public sealed record PageFileStamp(long Bytes, long CreationUtcTicks, long LastWriteUtcTicks)
{
    /// <summary>Whether all evidence fields are meaningful; unknown timestamps must never authorize a cache hit.</summary>
    public bool IsValid => Bytes > 0 && CreationUtcTicks > 0 && CreationUtcTicks <= DateTime.MaxValue.Ticks &&
        LastWriteUtcTicks > 0 && LastWriteUtcTicks <= DateTime.MaxValue.Ticks;
}
/// <summary>Opaque adapter copy identity plus worker-verified file metadata; no filename enters presentation state.</summary>
public sealed record PageSourceEvidence(Guid CopyId, PageFileStamp Stamp);

/// <summary>Shared framing and allocation limits enforced on both sides of the decoder process boundary.</summary>
public static class PageProtocol
{
    /// <summary>Maximum UTF-8 JSON header size; binary pixel data follows separately.</summary>
    public const int MaxHeaderBytes = 8192;
    /// <summary>Maximum preview dimension in either direction.</summary>
    public const int MaxDimension = 4096;
    /// <summary>At most four million display pixels, independent of source document dimensions.</summary>
    public const int MaxPixels = 4_000_000;
    /// <summary>Rejects unbounded dimensions and invalid page/rotation values before opening a file.</summary>
    public static void Validate(PageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 || request.PageIndex < 0 ||
            request.MaxWidth is < 1 or > MaxDimension || request.MaxHeight is < 1 or > MaxDimension ||
            request.QuarterTurns is < 0 or > 3 || request.ExpectedBytes is <= 0 || request.ExpectedPages < 0 ||
            request.ExpectedFormat is { } format && !NativeSourceFormat.IsSupported(format) || !Enum.IsDefined(request.Color) || !Enum.IsDefined(request.Purpose) || request.SourceCodePage is <= 0)
            throw new ArgumentException("Invalid render request.");
        request.Region?.ValidateWithin(double.MaxValue, double.MaxValue, integralPixels: false);
    }

    /// <summary>Fits a display rendition without exceeding dimensions or pixel capacity; source aspect ratio is preserved.</summary>
    public static (int Width, int Height) Fit(double width, double height, int maxWidth, int maxHeight)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid page dimensions.");
        double scale = Math.Min(Math.Min(maxWidth / width, maxHeight / height), Math.Sqrt(MaxPixels / width / height));
        return (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
    }
}
