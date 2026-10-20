using System.Diagnostics;
using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Single-threaded decoder owned exclusively by the isolated worker, never loaded by the WPF process.</summary>
/// <remarks>
/// Owns PDFium initialization and every native page/document/bitmap. Calls must not overlap.
/// Archive snapshots borrow request-local readonly views; private editing sources retain explicit path admission.
/// One parsed readonly PDF and bounded TIFF directory indexes contain no persistent source handles/views.
/// Cancellation/deadline is enforced by terminating the owning worker; native calls are not wrapped in Task.Run.
/// </remarks>
public sealed partial class PageDecoder : IDisposable
{
    private bool pdfInitialized, disposed;
    private readonly IAnnotationRasterizer? annotationRasterizer;
    private readonly IRasterPageDecoder? rasterDecoder;
    private readonly IPdfAnnotationAppearance? pdfAppearance;
    private readonly IPreviewPixelAccelerator? previewAccelerator;
    private readonly TiffPreviewDirectories tiffDirectories = new();
    /// <summary>Creates a worker-owned decoder; PDFium is loaded only when the first PDF is requested.</summary>
    public PageDecoder(IAnnotationRasterizer? annotationRasterizer = null, IRasterPageDecoder? rasterDecoder = null,
        IPdfAnnotationAppearance? pdfAppearance = null, IPreviewPixelAccelerator? previewAccelerator = null)
    { this.annotationRasterizer = annotationRasterizer; this.rasterDecoder = rasterDecoder; this.pdfAppearance = pdfAppearance; this.previewAccelerator = previewAccelerator; }

    /// <summary>Renders one bounded page and transfers its BGRA buffer to the IPC writer.</summary>
    public PageFrame Render(PageRequest request, AnnotationRenderPlan? annotations = null)
    {
        var workerWatch = Stopwatch.StartNew();
        using var snapshot = request.Snapshot is { } reference ? SourceSnapshotStream.Open(reference) : null;
        double? sourceViewMs = snapshot is null ? null : workerWatch.Elapsed.TotalMilliseconds;
        ObjectDisposedException.ThrowIf(disposed, this);
        PageProtocol.Validate(request);
        if (!Enum.IsDefined(request.Purpose)) throw new ArgumentException("Invalid render purpose.");
        if (annotations is not null)
        {
            AnnotationRenderProtocol.Validate(annotations);
            if (annotations.Request != request) throw new ArgumentException("Annotation viewport request mismatch.");
        }
        if (request.Purpose == PageRenderPurpose.Thumbnail) annotations = null;
        // File access stays inside the disposable worker and reports missing/access-denied separately.
        using var sourceLease = snapshot is null ? (Stream)OpenSource(request.FilePath) : snapshot.CreateReader();
        if (snapshot is null && (Path.GetExtension(request.FilePath).ToUpperInvariant() is ".TIF" or ".TIFF"))
            TiffDiagnostics.CaptureStructure(sourceLease, request.PageIndex);
        var validationWatch = Stopwatch.StartNew();
        ValidateMetadata(sourceLease, request);
        double validationMs = validationWatch.Elapsed.TotalMilliseconds;
        var watch = Stopwatch.StartNew();
        var result = Path.GetExtension(request.FilePath).ToUpperInvariant() switch
        {
            ".PDF" => RenderPdf(request, annotations, snapshot),
            ".TIF" or ".TIFF" => TiffPageDecoder.Render(request, annotationRasterizer, annotations, previewAccelerator, rasterDecoder as INativeRasterPixelDecoder, snapshot, tiffDirectories),
            ".JPG" or ".JPEG" or ".PNG" or ".BMP" when sourceLease is FileStream rasterSource => RenderRaster(request, annotations, rasterSource),
            _ => throw new NotSupportedException("Unsupported image format.")
        };
        if (request.ExpectedPages > 0 && result.PageCount != request.ExpectedPages) throw new FileMetadataMismatchException()
            { Diagnostic = new("SourceMetadata", "PageCountMismatch", Expected: request.ExpectedPages, Actual: result.PageCount) };
        var evidence = request.Snapshot?.Stamp ?? CaptureStamp((FileStream)sourceLease);
        return result with { SourceGeneration = request.Snapshot?.Generation ?? Guid.Empty, Purpose = request.Purpose,
            DecodeMilliseconds = watch.ElapsedMilliseconds, SourceEvidence = evidence is null ? null : new(Guid.Empty, evidence),
            PdfDiagnostics = result.PdfDiagnostics is { } pdf ? pdf with
            { SourceViewMilliseconds = sourceViewMs, SourceValidationMilliseconds = validationMs,
                WorkerRenderMilliseconds = workerWatch.Elapsed.TotalMilliseconds } : null };
    }

    /// <summary>Validates current source header/size and reads bounded handle metadata without decoding any page.</summary>
    /// <remarks>Used by the private worker cache protocol, not as authorization. Caller owns the temporary read
    /// lease; no handle is retained to block archive writers after this request.</remarks>
    public PageFileStamp? Probe(PageRequest request)
    {
        using var snapshot = request.Snapshot is { } reference ? SourceSnapshotStream.Open(reference) : null;
        ObjectDisposedException.ThrowIf(disposed, this); PageProtocol.Validate(request);
        using var source = snapshot is null ? (Stream)OpenSource(request.FilePath) : snapshot.CreateReader();
        ValidateMetadata(source, request); return request.Snapshot?.Stamp ?? CaptureStamp((FileStream)source);
    }
    private static FileStream OpenSource(string path)
    {
        try { return File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            string reason = error is FileNotFoundException or DirectoryNotFoundException ? "SourceMissing" :
                error is UnauthorizedAccessException ? "AccessDenied" : error.HResult == unchecked((int)0x80070020) ? "SharingViolation" :
                error.HResult == unchecked((int)0x80070021) ? "LockViolation" : "ReadLeaseOpenFailed";
            string kind = "Unknown";
            try { kind = (File.GetAttributes(path) & FileAttributes.Directory) != 0 ? "Directory" : "File"; }
            catch (Exception metadataError) when (metadataError is IOException or UnauthorizedAccessException)
            { if (metadataError is FileNotFoundException or DirectoryNotFoundException) kind = "Missing"; }
            error.Data[PageFailureDiagnostic.ExceptionDataKey] = new PageFailureDiagnostic("SourceOpen", reason, error.GetType().Name) { SourceObjectKind = kind };
            throw;
        }
    }
    /// <summary>Captures metadata from the same protected handle; unavailable evidence disables caching, not valid fresh decoding.</summary>
    private static PageFileStamp? CaptureStamp(FileStream source)
    {
        try
        {
            var stamp = new PageFileStamp(source.Length, File.GetCreationTimeUtc(source.SafeFileHandle).Ticks, File.GetLastWriteTimeUtc(source.SafeFileHandle).Ticks);
            return stamp.IsValid ? stamp : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>Checks bounded file identity evidence before decoding; the read lease prevents concurrent Windows writers/deleters.</summary>
    /// <remarks>Reads at most 1024 bytes. This validates declared size/format/page count, not a cryptographic content
    /// checksum. A mismatch never silently falls through to another archive copy. Native decoding remains the format parser.</remarks>
    private static void ValidateMetadata(Stream source, PageRequest request)
    {
        if (request.ExpectedBytes is { } bytes && source.Length != bytes) throw new FileMetadataMismatchException()
            { Diagnostic = new("SourceMetadata", "ByteLengthMismatch", Expected: bytes, Actual: source.Length) };
        if (request.ExpectedFormat is null) return;
        Span<byte> header = stackalloc byte[1024]; int count = source.Read(header); header = header[..count];
        bool matches = NativeSourceFormat.Matches(request.ExpectedFormat, header);
        if (!matches)
        {
            string actual = "Unknown";
            foreach (string format in new[] { "TIF", "PDF", "JPG", "PNG", "BMP" })
                if (NativeSourceFormat.Matches(format, header)) { actual = format; break; }
            throw new FileMetadataMismatchException()
                { Diagnostic = new("SourceMetadata", "FormatMagicMismatch", ExpectedFormat: request.ExpectedFormat, ActualFormat: actual) };
        }
    }

    /// <summary>Local-raster draft layers use the common portable compositor; preview never grants native conversion/save capability.</summary>
    private PageFrame RenderRaster(PageRequest request, AnnotationRenderPlan? annotations, FileStream source)
    {
        if (NativePixelColorConversion.IsMonochrome(request.Color))
        {
            using IRasterMonochromeSource samples = NativeSourceFormat.FromPath(request.FilePath) switch
            {
                "BMP" => BmpNativeOutputSource.Borrow(source, CancellationToken.None),
                "JPG" or "PNG" when rasterDecoder is INativeRasterPixelDecoder nativeDecoder =>
                    DecodedRasterNativeSource.Borrow(source, NativeSourceFormat.FromPath(request.FilePath)!, nativeDecoder, CancellationToken.None),
                _ => throw new UnsupportedDocumentFeaturesException()
            };
            return annotations is null ? RasterMonochromePreview.Render(request, samples) :
                RasterAnnotationPreview.Composite(request, annotations, source, samples.Encoded, () => RasterMonochromePreview.Render(request, samples), annotationRasterizer);
        }
        var decoder = rasterDecoder ?? throw new NotSupportedException("Raster backend unavailable.");
        return annotations is null ? decoder.Render(request) : RasterAnnotationPreview.Render(request, annotations, source, decoder, annotationRasterizer);
    }

    /// <summary>Releases PDFium after all per-request resources have been closed.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        readOnlyPdf?.Dispose(); readOnlyPdf = null;
        if (pdfInitialized) fpdfview.FPDF_DestroyLibrary();
    }

    /// <summary>Owns nested PDF handles and pins only the bounded output frame; every exit releases resources in reverse order.</summary>
    private PageFrame RenderPdf(PageRequest request, AnnotationRenderPlan? annotations, SourceSnapshotStream? snapshot = null)
    {
        // TIFF-only sessions do not pay native PDF load/initialization costs or retain its working set.
        if (!pdfInitialized) { fpdfview.FPDF_InitLibrary(); pdfInitialized = true; }
        var documentWatch = Stopwatch.StartNew();
        bool reusable = snapshot is not null && annotations is null && request.Color == NativePixelColor.Preserve;
        bool opened = true;
        FpdfDocumentT? document;
        if (reusable)
        {
            if (readOnlyPdf is not null && readOnlyPdf.Generation != request.Snapshot!.Generation)
            { readOnlyPdf.Dispose(); readOnlyPdf = null; }
            readOnlyPdf ??= new(request.Snapshot!.Generation, snapshot!.Length);
            opened = readOnlyPdf.Document is null;
            document = readOnlyPdf.Bind(snapshot!);
        }
        else document = snapshot is null ? fpdfview.FPDF_LoadDocument(request.FilePath, null) :
            fpdfview.FPDF_LoadMemDocument64(snapshot.Address, checked((ulong)snapshot.Length), null);
        double documentMs = documentWatch.Elapsed.TotalMilliseconds;
        if (document is null) throw new InvalidDataException("PDF cannot be opened.");
        try
        {
            int formType = fpdf_formfill.FPDF_GetFormType(document);
            // AcroForm/signature widgets have static appearances and are readable without enabling
            // form input or document actions. XFA still needs a separate, unsupported layout engine.
            if (formType is not (0 or 1)) throw new UnsupportedDocumentFeaturesException()
                { Diagnostic = new("PdfFeatures", "XfaFormUnsupported", Actual: formType) };
            int count = fpdfview.FPDF_GetPageCount(document);
            // Archive metadata recovery needs the actual count even when the saved page is
            // outside it. Private path-based requests retain their existing range refusal.
            if (snapshot is not null && count > 0 && request.ExpectedPages > 0 && request.ExpectedPages != count)
                throw new FileMetadataMismatchException()
                { Diagnostic = new("SourceMetadata", "PageCountMismatch", Expected: request.ExpectedPages, Actual: count) };
            if (request.PageIndex >= count) throw new ArgumentOutOfRangeException(nameof(request.PageIndex));
            var pageWatch = Stopwatch.StartNew();
            var page = fpdfview.FPDF_LoadPage(document, request.PageIndex);
            double pageMs = pageWatch.Elapsed.TotalMilliseconds;
            if (page is null) throw new InvalidDataException("PDF page cannot be opened.");
            try
            {
                double sourceWidth = fpdfview.FPDF_GetPageWidth(page), sourceHeight = fpdfview.FPDF_GetPageHeight(page);
                var region = request.Region;
                region?.ValidateWithin(sourceWidth, sourceHeight, integralPixels: false);
                NativeEditingPage? prepared = null;
                if (annotations is not null || NativePixelColorConversion.IsMonochrome(request.Color))
                    prepared = new(request.PageIndex, fpdfview.FPDF_GetPageWidthF(page), fpdfview.FPDF_GetPageHeightF(page),
                        72, 72, Pdf: PdfNativeGeometry.Read(page));
                if (NativePixelColorConversion.IsMonochrome(request.Color))
                    _ = PdfMonochromePage.Apply(document, page, prepared!, region ?? new(0, 0, sourceWidth, sourceHeight),
                        request.Color, CancellationToken.None);
                if (annotations is not null)
                {
                    int originalLayers = fpdf_annot.FPDFPageGetAnnotCount(page);
                    if (!annotations.Removed.IsDefault && annotations.Removed.Any(ordinal => ordinal >= originalLayers))
                        throw new FileMetadataMismatchException();
                    PdfAnnotationAuthoring.Apply(document, page, prepared!, annotations.Edits, pdfAppearance, new(), CancellationToken.None);
                    PdfAnnotationPreview.Apply(page, annotations);
                }
                double width = region?.Width ?? sourceWidth, height = region?.Height ?? sourceHeight;
                bool showLayers = request.Purpose != PageRenderPurpose.Thumbnail && annotations?.Mode != "Hidden";
                using var form = formType == 1 && showLayers ? new PdfReadOnlyForm(document, page, request.PageIndex) : null;
                if (request.QuarterTurns % 2 != 0) (width, height) = (height, width);
                var size = PageProtocol.Fit(width, height, request.MaxWidth, request.MaxHeight);
                int bitmapWidth = region is not null && request.QuarterTurns % 2 != 0 ? size.Height : size.Width;
                int bitmapHeight = region is not null && request.QuarterTurns % 2 != 0 ? size.Width : size.Height;
                int left = 0, top = 0, fullWidth = size.Width, fullHeight = size.Height;
                if (region is not null)
                {
                    double scaleX = bitmapWidth / region.Width, scaleY = bitmapHeight / region.Height;
                    // Device viewport integers bound native math; only preview sampling is rounded, not the stored point crop.
                    double deviceWidth = Math.Round(sourceWidth * scaleX), deviceHeight = Math.Round(sourceHeight * scaleY);
                    if (!double.IsFinite(deviceWidth) || !double.IsFinite(deviceHeight) || deviceWidth is < 1 or > 100_000_000 || deviceHeight is < 1 or > 100_000_000)
                        throw new NotSupportedException("PDF crop exceeds bounded device coordinates.");
                    fullWidth = (int)deviceWidth; fullHeight = (int)deviceHeight;
                    left = -(int)Math.Round(region.X * scaleX); top = -(int)Math.Round(region.Y * scaleY);
                }
                byte[] pixels = new byte[checked(bitmapWidth * bitmapHeight * 4)];
                var rasterWatch = Stopwatch.StartNew();
                // PDFium borrows this pinned output buffer; no native-to-managed full-frame copy is needed.
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    var bitmap = fpdfview.FPDFBitmapCreateEx(bitmapWidth, bitmapHeight, 4, pin.AddrOfPinnedObject(), bitmapWidth * 4);
                    if (bitmap is null) throw new InvalidDataException("PDF bitmap allocation failed.");
                    try
                    {
                        fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, bitmapWidth, bitmapHeight, 0xFFFFFFFF);
                        // Widgets require the separate static form appearance pass. No form actions execute.
                        fpdfview.FPDF_RenderPageBitmap(bitmap, page, left, top, fullWidth, fullHeight, region is null ? request.QuarterTurns : 0,
                            showLayers ? 1 : 0);
                        form?.Draw(bitmap, left, top, fullWidth, fullHeight, region is null ? request.QuarterTurns : 0);
                    }
                    finally { fpdfview.FPDFBitmapDestroy(bitmap); }
                }
                finally { pin.Free(); }
                if (region is not null) pixels = PreviewPixelTransform.Apply(pixels, bitmapWidth, bitmapHeight, request.QuarterTurns, region.FlipX, region.FlipY, previewAccelerator);
                var frame = new PageFrame(count, size.Width, size.Height, pixels, 0);
                return frame with { PdfDiagnostics = new(opened ? 1 : 0, documentMs, pageMs, rasterWatch.Elapsed.TotalMilliseconds)
                    { SourceReadCalls = reusable ? readOnlyPdf!.ReadCalls : null, SourceReadBytes = reusable ? readOnlyPdf!.ReadBytes : null }, StampView = StampPageViewFactory.Pdf(sourceWidth, sourceHeight, request, frame),
                    // Optional detail metadata has a bounded geometry budget; do not turn it into a new overview refusal.
                    SourceGeometry = sourceWidth <= 200000 && sourceHeight <= 200000
                        ? new(sourceWidth, sourceHeight, "PdfPoints", request.PageIndex, request.QuarterTurns) : null };
            }
            finally { fpdfview.FPDF_ClosePage(page); }
        }
        finally { if (reusable) readOnlyPdf!.Unbind(); else fpdfview.FPDF_CloseDocument(document); }
    }
}
