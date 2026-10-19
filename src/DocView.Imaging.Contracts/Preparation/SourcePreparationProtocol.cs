namespace DocView.Imaging.Contracts;

/// <summary>Private one-shot working-copy request; paths are trusted adapter input and never logged.</summary>
/// <remarks>The worker reads SourcePath only and exclusively creates PreparedPath. Expected metadata is an
/// authorized archive revision; null/zero is allowed only for a user-selected local import. No DB access.</remarks>
public sealed record SourcePreparationRequest(string SourcePath, string PreparedPath, long? ExpectedBytes = null,
    string? ExpectedFormat = null, int ExpectedPages = 0, int Version = 1);

/// <summary>Original PDF bottom-left page box, retained independently of normalized top-left editing extents.</summary>
public sealed record NativePdfBox(double Left, double Bottom, double Right, double Top);

/// <summary>Original raster tags needed to preserve source orientation/density instead of guessing it.</summary>
/// <remarks>Unit is TIFF ResolutionUnit, including its default; null X/Y means absent or zero (unknown) density.
/// The immutable source retains its exact original tags; null never authorizes inventing physical DPI.
/// This is an inspection summary, not a complete tag/annotation rewrite contract.</remarks>
public sealed record NativeTiffPage(int RawWidth, int RawHeight, int Orientation, double? XResolution, double? YResolution, int Unit);

/// <summary>Original local raster facts retained separately from normalized editing coordinates and output format.</summary>
/// <remarks>Raw DPI may be absent independently on each axis. Orientation uses EXIF 1–8; no fallback density is
/// invented. Unknown metadata/ICC/alpha/depth remain in the original artifact, not represented by these facts.</remarks>
public sealed record NativeRasterPage(int RawWidth, int RawHeight, int Orientation, double? RawDpiX, double? RawDpiY)
{
    /// <summary>Validates single-page IPC facts and their normalized projection before retaining an artifact or inspecting layers.</summary>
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

/// <summary>Original PDF geometry required to reverse top-left normalization exactly once during preparation.</summary>
/// <remarks>Null MediaBox/CropBox mean no direct page-dictionary entry, not absence of an inherited box.
/// EffectiveBox is the native inherited/default media/crop intersection before rotation. A writer must keep
/// direct-box absence separate from effective geometry and never synthesize a source entry during inspection.
/// Direct finite values may be reversed/empty; retain them raw, while EffectiveBox must have positive extents.</remarks>
public sealed record NativePdfPage(int QuarterTurns, NativePdfBox? MediaBox, NativePdfBox? CropBox, NativePdfBox EffectiveBox);

/// <summary>One inspected source page without raster bytes or live native handles.</summary>
/// <remarks>Width/Height are normalized top-left raster/TIFF pixel or PDF point extents; raster density may be absent.
/// Exactly one format-specific facts object must be present. SourcePageIndex is stable and zero-based.</remarks>
public sealed record NativeEditingPage(int SourcePageIndex, double Width, double Height, double? DpiX, double? DpiY,
    NativeTiffPage? Tiff = null, NativePdfPage? Pdf = null, NativeRasterPage? Raster = null);

/// <summary>Bounded metadata batch, final working-copy receipt, or a sanitized terminal error.</summary>
/// <remarks>Kind is Pages/Ready/Error; only Ready has the SHA256 receipt. Partial Pages never transfer file ownership.</remarks>
public sealed record SourcePreparationReply(string Kind, int PageCount, long Bytes, string Format,
    NativeEditingPage[] Pages, string? Sha256 = null, string? Error = null, int Version = 1)
{
    /// <summary>Exact independently reopened mark on Ready only; null for ordinary preparation and page batches.</summary>
    public string? ReleaseMark { get; init; }
    /// <summary>Optional numeric Windows cause on Error only; never a path/message or success authority.</summary>
    public int? FileFailureHResult { get; init; }
    /// <summary>Optional typed capability reason on Unsupported output errors only.</summary>
    public NativeOutputRefusal? OutputRefusal { get; init; }
    /// <summary>Optional v1 worker-local codec diagnostics on terminal Ready only.</summary>
    public TiffRequestDiagnostics? TiffDiagnostics { get; init; }
}

/// <summary>Framing and allocation limits shared by private preparation host and adapter.</summary>
public static class SourcePreparationProtocol
{
    /// <summary>Maximum input JSON; source/output filenames cannot grow the transport unboundedly.</summary>
    public const int MaximumRequestBytes = 8192;
    /// <summary>Maximum metadata reply, independent of source file/image dimensions.</summary>
    public const int MaximumReplyBytes = 128 * 1024;
    /// <summary>Metadata pages per reply; no eager whole-document raster buffers.</summary>
    public const int BatchPages = 128;
    /// <summary>Upper native page count; the current TIFF directory API has a separately lower bound.</summary>
    public const int MaximumPages = 100000;
    /// <summary>Maximum compressed source bytes per working artifact, not a decoder memory allowance.</summary>
    public const long MaximumSourceBytes = 1024L * 1024 * 1024;
    /// <summary>Rejects protocol/path/metadata inconsistencies before any file is created.</summary>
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
