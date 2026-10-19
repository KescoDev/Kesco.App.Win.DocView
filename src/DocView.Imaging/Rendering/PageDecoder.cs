using System.Diagnostics;
using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Однопоточный декодер в исключительном владении изолированного рабочего процесса; в процесс WPF не загружается.</summary>
/// <remarks>
/// Owns PDFium initialization and every native page/document/bitmap. Calls must not overlap.
/// Files are opened read-only per request, so changes and handle ownership are explicit.
/// Cancellation/deadline is enforced by terminating the owning worker; native calls are not wrapped in Task.Run.
/// </remarks>
public sealed class PageDecoder : IDisposable
{
    private bool pdfInitialized, disposed;
    private readonly IAnnotationRasterizer? annotationRasterizer;
    private readonly IRasterPageDecoder? rasterDecoder;
    private readonly IPdfAnnotationAppearance? pdfAppearance;
    private readonly IPreviewPixelAccelerator? previewAccelerator;
    /// <summary>Создаёт декодер рабочего процесса; PDFium загружается только при первом запросе PDF.</summary>
    public PageDecoder(IAnnotationRasterizer? annotationRasterizer = null, IRasterPageDecoder? rasterDecoder = null,
        IPdfAnnotationAppearance? pdfAppearance = null, IPreviewPixelAccelerator? previewAccelerator = null)
    { this.annotationRasterizer = annotationRasterizer; this.rasterDecoder = rasterDecoder; this.pdfAppearance = pdfAppearance; this.previewAccelerator = previewAccelerator; }

    /// <summary>Отрисовывает ограниченную страницу и передаёт её буфер BGRA писателю межпроцессного канала.</summary>
    public PageFrame Render(PageRequest request, AnnotationRenderPlan? annotations = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        PageProtocol.Validate(request);
        if (!Enum.IsDefined(request.Purpose)) throw new ArgumentException("Invalid render purpose.");
        if (annotations is not null)
        {
            AnnotationRenderProtocol.Validate(annotations);
            if (annotations.Request != request) throw new ArgumentException("Annotation viewport request mismatch.");
        }
        if (request.Purpose == PageRenderPurpose.Thumbnail) annotations = null;
        // Доступ к файлам остаётся в освобождаемом рабочем процессе и отдельно сообщает отсутствие файла или отказ доступа.
        using var sourceLease = OpenSource(request.FilePath);
        if (Path.GetExtension(request.FilePath).ToUpperInvariant() is ".TIF" or ".TIFF")
            TiffDiagnostics.CaptureStructure(sourceLease, request.PageIndex);
        ValidateMetadata(sourceLease, request);
        var watch = Stopwatch.StartNew();
        var result = Path.GetExtension(request.FilePath).ToUpperInvariant() switch
        {
            ".PDF" => RenderPdf(request, annotations),
            ".TIF" or ".TIFF" => TiffPageDecoder.Render(request, annotationRasterizer, annotations, previewAccelerator, rasterDecoder as INativeRasterPixelDecoder),
            ".JPG" or ".JPEG" or ".PNG" or ".BMP" => RenderRaster(request, annotations, sourceLease),
            _ => throw new NotSupportedException("Unsupported image format.")
        };
        if (request.ExpectedPages > 0 && result.PageCount != request.ExpectedPages) throw new FileMetadataMismatchException()
            { Diagnostic = new("SourceMetadata", "PageCountMismatch", Expected: request.ExpectedPages, Actual: result.PageCount) };
        var evidence = CaptureStamp(sourceLease);
        return result with { Purpose = request.Purpose, DecodeMilliseconds = watch.ElapsedMilliseconds, SourceEvidence = evidence is null ? null : new(Guid.Empty, evidence) };
    }

    /// <summary>Проверяет текущие заголовок и размер источника и читает ограниченные метаданные дескриптора без декодирования страницы.</summary>
    /// <remarks>Used by the private worker cache protocol, not as authorization. Caller owns the temporary read
    /// lease; no handle is retained to block archive writers after this request.</remarks>
    public PageFileStamp? Probe(PageRequest request)
    {
        ObjectDisposedException.ThrowIf(disposed, this); PageProtocol.Validate(request);
        using var source = OpenSource(request.FilePath);
        ValidateMetadata(source, request); return CaptureStamp(source);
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
    /// <summary>Получает метаданные того же защищённого дескриптора; недоступное подтверждение отключает кэширование, но не допустимое новое декодирование.</summary>
    private static PageFileStamp? CaptureStamp(FileStream source)
    {
        try
        {
            var stamp = new PageFileStamp(source.Length, File.GetCreationTimeUtc(source.SafeFileHandle).Ticks, File.GetLastWriteTimeUtc(source.SafeFileHandle).Ticks);
            return stamp.IsValid ? stamp : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>Проверяет ограниченное подтверждение идентичности файла до декодирования; удержание чтения не допускает параллельную запись и удаление Windows.</summary>
    /// <remarks>Reads at most 1024 bytes. This validates declared size/format/page count, not a cryptographic content
    /// checksum. A mismatch never silently falls through to another archive copy. Native decoding remains the format parser.</remarks>
    private static void ValidateMetadata(FileStream source, PageRequest request)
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

    /// <summary>Черновые слои локального растра используют общую переносимую композицию; просмотр не даёт возможности преобразования и сохранения средствами формата.</summary>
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

    /// <summary>Освобождает PDFium после закрытия всех ресурсов запросов.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (pdfInitialized) fpdfview.FPDF_DestroyLibrary();
    }

    /// <summary>Владеет вложенными дескрипторами PDF и закрепляет только ограниченный выходной кадр; любой выход освобождает ресурсы в обратном порядке.</summary>
    private PageFrame RenderPdf(PageRequest request, AnnotationRenderPlan? annotations)
    {
        // Сеансы только TIFF не тратятся на загрузку и инициализацию собственного PDF и не удерживают его рабочую память.
        if (!pdfInitialized) { fpdfview.FPDF_InitLibrary(); pdfInitialized = true; }
        var documentWatch = Stopwatch.StartNew();
        var document = fpdfview.FPDF_LoadDocument(request.FilePath, null);
        double documentMs = documentWatch.Elapsed.TotalMilliseconds;
        if (document is null) throw new InvalidDataException("PDF cannot be opened.");
        try
        {
            int formType = fpdf_formfill.FPDF_GetFormType(document);
            // Элементы AcroForm и подписи имеют статическое оформление и читаются без включения
            // ввода форм или действий документа. XFA по-прежнему требует отдельного неподдерживаемого механизма компоновки.
            if (formType is not (0 or 1)) throw new UnsupportedDocumentFeaturesException()
                { Diagnostic = new("PdfFeatures", "XfaFormUnsupported", Actual: formType) };
            int count = fpdfview.FPDF_GetPageCount(document);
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
                    // Целочисленная область устройства ограничивает собственные вычисления; округляется только выборка просмотра, а не сохранённая обрезка в пунктах.
                    double deviceWidth = Math.Round(sourceWidth * scaleX), deviceHeight = Math.Round(sourceHeight * scaleY);
                    if (!double.IsFinite(deviceWidth) || !double.IsFinite(deviceHeight) || deviceWidth is < 1 or > 100_000_000 || deviceHeight is < 1 or > 100_000_000)
                        throw new NotSupportedException("PDF crop exceeds bounded device coordinates.");
                    fullWidth = (int)deviceWidth; fullHeight = (int)deviceHeight;
                    left = -(int)Math.Round(region.X * scaleX); top = -(int)Math.Round(region.Y * scaleY);
                }
                byte[] pixels = new byte[checked(bitmapWidth * bitmapHeight * 4)];
                var rasterWatch = Stopwatch.StartNew();
                // PDFium заимствует закреплённый выходной буфер; полное копирование кадра из собственной памяти в управляемую не нужно.
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    var bitmap = fpdfview.FPDFBitmapCreateEx(bitmapWidth, bitmapHeight, 4, pin.AddrOfPinnedObject(), bitmapWidth * 4);
                    if (bitmap is null) throw new InvalidDataException("PDF bitmap allocation failed.");
                    try
                    {
                        fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, bitmapWidth, bitmapHeight, 0xFFFFFFFF);
                        // Элементы форм требуют отдельного прохода статического оформления. Действия форм не выполняются.
                        fpdfview.FPDF_RenderPageBitmap(bitmap, page, left, top, fullWidth, fullHeight, region is null ? request.QuarterTurns : 0,
                            showLayers ? 1 : 0);
                        form?.Draw(bitmap, left, top, fullWidth, fullHeight, region is null ? request.QuarterTurns : 0);
                    }
                    finally { fpdfview.FPDFBitmapDestroy(bitmap); }
                }
                finally { pin.Free(); }
                if (region is not null) pixels = PreviewPixelTransform.Apply(pixels, bitmapWidth, bitmapHeight, request.QuarterTurns, region.FlipX, region.FlipY, previewAccelerator);
                var frame = new PageFrame(count, size.Width, size.Height, pixels, 0);
                return frame with { PdfDiagnostics = new(1, documentMs, pageMs, rasterWatch.Elapsed.TotalMilliseconds), StampView = StampPageViewFactory.Pdf(sourceWidth, sourceHeight, request, frame),
                    // Необязательные подробные метаданные имеют ограничение геометрии; не превращаем его в новый отказ обзорного просмотра.
                    SourceGeometry = sourceWidth <= 200000 && sourceHeight <= 200000
                        ? new(sourceWidth, sourceHeight, "PdfPoints", request.PageIndex, request.QuarterTurns) : null };
            }
            finally { fpdfview.FPDF_ClosePage(page); }
        }
        finally { fpdfview.FPDF_CloseDocument(document); }
    }
}
