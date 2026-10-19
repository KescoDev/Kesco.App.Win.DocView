using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Встраивание допустимых строк растра и TIFF без потерь только рабочего процесса, включая явно обрезанный и монохромный JPEG.</summary>
/// <remarks>Requires the writer's exclusive PDFium lifetime. Rows are normalized before physical crop;
/// preview buffers and caches are never borrowed. One native BGR bitmap is copied into the page image and
/// destroyed before transfer. Caller owns the returned document and its source adapter/guard/scratch.
/// Parent job memory/deadline remains mandatory for non-cooperative native allocation/serialization.</remarks>
internal static class PdfRasterSource
{
    /// <summary>Заполняет одну заимствованную непрозрачную строку BGR исходной обрезки; поставщик владеет удержанием источника и декодером, не сохраняя буфер вызывающей стороны.</summary>
    internal delegate void ReadSourceRow(int left, int top, int width, Span<byte> row, CancellationToken token);
    internal const long MaximumPagePixels = 12_000_000;
    internal const long MaximumIncludedPixels = 24_000_000;

    /// <summary>Закрытое подтверждение отсчётов для сравнения закрытого результата; в рабочий журнал не сохраняется.</summary>
    internal sealed record PixelProof(int Width, int Height, string Sha256);

    /// <summary>Явные обрезка и монохромный режим требуют получения пикселей; полный цветной JPEG сохраняет исходные сжатые байты.</summary>
    internal static bool RequiresSamples(NativeOutputPage intent) => NativePixelColorConversion.IsMonochrome(intent.Color) ||
        intent.Crop.X != 0 || intent.Crop.Y != 0 || intent.Crop.Width != intent.Page.Width || intent.Crop.Height != intent.Page.Height;

    /// <summary>Проверяет все независимые от источника возможности до выделения памяти вывода и декодирования библиотекой.</summary>
    internal static long Validate(NativeOutputPage intent, NativeOutputSource source)
    {
        var page = intent.Page; var raw = page.Raster ?? throw new ArgumentException("Missing raster PDF source facts."); raw.Validate(page);
        string? format = NativeSourceFormat.FromPath(source.FilePath);
        if (format is not ("BMP" or "PNG" or "JPG") || source.ExpectedPages != 1 || page.SourcePageIndex != 0 ||
            page.DpiX is null || page.DpiY is null || !intent.RemovedOrdinals.IsDefaultOrEmpty ||
            format == "PNG" && source.ExpectedBytes > NativeRasterDecodeLimits.MaximumPngBytes ||
            format == "JPG" && (source.ExpectedBytes > NativeRasterDecodeLimits.MaximumJpegBytes || !RequiresSamples(intent)))
            throw new UnsupportedDocumentFeaturesException();
        intent.Crop.ValidateWithin(page.Width, page.Height, integralPixels: true);
        long pixels = checked((long)intent.Crop.Width * (long)intent.Crop.Height);
        if (pixels > MaximumPagePixels) throw new UnsupportedDocumentFeaturesException();
        if (!intent.Edits.IsDefaultOrEmpty && (page.DpiX != page.DpiY || intent.Annotations is not (NativeAnnotationOutput.Keep or NativeAnnotationOutput.Burn) ||
            intent.Annotations == NativeAnnotationOutput.Keep && (intent.Crop.FlipX || intent.Crop.FlipY) || intent.Edits.Any(edit => edit.SourceOrdinal is not null)))
            throw new UnsupportedDocumentFeaturesException();
        _ = PdfRasterPageConversion.PhysicalSize(page); return pixels;
    }

    /// <summary>Передаёт закрытую страницу библиотеки и подтверждение отсчётов RGB; освобождает заимствование исходной страницы при любом результате.</summary>
    /// <remarks>Calls are sequential within one output writer. Crop extracts pixels rather than hiding them
    /// with a PDF clipping box. Mono runs before embedding; notes remain independently authored vector layers.
    /// Cancellation is checked per row and around native calls; parent terminates a native stall.</remarks>
    internal static (FpdfDocumentT Document, NativeEditingPage Page, PixelProof Proof) Create(IRasterTiffOutputSource source,
        NativeOutputPage intent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); source.Confirm(intent.Page);
        var rows = source as IRasterMonochromeSource ?? throw new UnsupportedDocumentFeaturesException();
        try { return Create(intent, rows.ReadRow, token); }
        finally { source.ReleasePixels(); }
    }

    /// <summary>Встраивает исходные строки независимо от однокадрового растрового или TIFF-контейнера; временем жизни поставщика строк владеет вызывающая сторона.</summary>
    /// <remarks>Called only after provider-specific admission/geometry/profile/layer validation. It owns the
    /// native temporary page and bitmap until the document transfers; errors close all partial native state.</remarks>
    internal static (FpdfDocumentT Document, NativeEditingPage Page, PixelProof Proof) Create(NativeOutputPage intent,
        ReadSourceRow readRow, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int width = checked((int)intent.Crop.Width), height = checked((int)intent.Crop.Height);
        var physical = PdfRasterPageConversion.PhysicalSize(intent.Page);
        var document = fpdf_edit.FPDF_CreateNewDocument() ?? throw new IOException("Raster PDF allocation failed.");
        try
        {
            var page = fpdf_edit.FPDFPageNew(document, 0, physical.Width, physical.Height) ?? throw new IOException("Raster PDF page allocation failed.");
            NativeEditingPage metadata; PixelProof proof;
            try
            {
                var image = fpdf_edit.FPDFPageObjNewImageObj(document) ?? throw new IOException("Raster PDF image allocation failed."); bool inserted = false;
                try
                {
                    var bitmap = fpdfview.FPDFBitmapCreateEx(width, height, 2, IntPtr.Zero, 0) ?? throw new IOException("Raster PDF bitmap allocation failed.");
                    try
                    {
                        proof = Fill(bitmap, readRow, intent, width, height, token);
                        if (fpdf_edit.FPDFImageObjSetBitmap(null!, 0, image, bitmap) == 0) throw new IOException("Raster PDF sample embedding failed.");
                    }
                    finally { fpdfview.FPDFBitmapDestroy(bitmap); }
                    token.ThrowIfCancellationRequested();
                    double nativeWidth = fpdfview.FPDF_GetPageWidthF(page), nativeHeight = fpdfview.FPDF_GetPageHeightF(page);
                    double left = intent.Crop.X / intent.Page.Width * nativeWidth;
                    double right = (intent.Crop.X + intent.Crop.Width) / intent.Page.Width * nativeWidth;
                    double top = intent.Crop.Y / intent.Page.Height * nativeHeight;
                    double bottom = (intent.Crop.Y + intent.Crop.Height) / intent.Page.Height * nativeHeight;
                    // Встраиваются только отсчёты области интереса; полное пространство координат сохраняет независимость геометрии AP и шрифта заметки от обрезки.
                    if (nativeWidth <= 0 || nativeHeight <= 0 ||
                        fpdf_edit.FPDFImageObjSetMatrix(image, right - left, 0, 0, bottom - top, left, nativeHeight - bottom) == 0)
                        throw new IOException("Raster PDF physical matrix failed.");
                    fpdf_edit.FPDFPageInsertObject(page, image); inserted = true;
                    if (fpdf_edit.FPDFPageGenerateContent(page) == 0) throw new IOException("Raster PDF content generation failed.");
                    metadata = new(0, nativeWidth, nativeHeight, 72, 72, Pdf: PdfNativeGeometry.Read(page));
                }
                finally { if (!inserted) fpdf_edit.FPDFPageObjDestroy(image); }
            }
            finally { fpdfview.FPDF_ClosePage(page); }
            token.ThrowIfCancellationRequested(); return (document, metadata, proof);
        }
        catch { fpdfview.FPDF_CloseDocument(document); throw; }
    }

    /// <summary>Заполняет только ограниченные нормализованные строки и хеширует байты RGB, которые обязано сохранить непрозрачное встраивание BGR в PDFium.</summary>
    private static unsafe PixelProof Fill(FpdfBitmapT bitmap, ReadSourceRow readRow, NativeOutputPage intent,
        int width, int height, CancellationToken token)
    {
        int rowBytes = checked(width * 3), stride = fpdfview.FPDFBitmapGetStride(bitmap);
        var address = fpdfview.FPDFBitmapGetBuffer(bitmap);
        if (fpdfview.FPDFBitmapGetWidth(bitmap) != width || fpdfview.FPDFBitmapGetHeight(bitmap) != height ||
            fpdfview.FPDFBitmapGetFormat(bitmap) != 2 || address == IntPtr.Zero || stride < rowBytes || stride > rowBytes + 3)
            throw new IOException("Raster PDF bitmap geometry differs.");
        var target = new Span<byte>((void*)address, checked(stride * height)); byte[] row = new byte[rowBytes];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            for (int y = 0; y < height; y++)
            {
                token.ThrowIfCancellationRequested();
                readRow(checked((int)intent.Crop.X), checked((int)intent.Crop.Y + y), width, row, token);
                if (NativePixelColorConversion.IsMonochrome(intent.Color))
                    for (int x = 0; x < rowBytes; x += 3)
                    {
                        if ((x & 4095) == 0) token.ThrowIfCancellationRequested();
                        byte value = NativePixelColorConversion.Convert(row[x + 2], row[x + 1], row[x], intent.Color);
                        row[x] = row[x + 1] = row[x + 2] = value;
                    }
                var destination = target.Slice(y * stride, stride); row.CopyTo(destination); destination[rowBytes..].Clear();
                for (int x = 0; x < rowBytes; x += 3) (row[x], row[x + 2]) = (row[x + 2], row[x]);
                hash.AppendData(row);
            }
            token.ThrowIfCancellationRequested(); return new(width, height, Convert.ToHexString(hash.GetHashAndReset()));
        }
        finally { Array.Clear(row); }
    }

    /// <summary>Требует точные размеры повторно открытого базового изображения и совпадение декодированного RGB; Burn добавляет только отдельную Form библиотеки.</summary>
    internal static void Verify(FpdfPageT page, PixelProof proof, CancellationToken token, bool allowFlattenedAppearance = false)
    {
        token.ThrowIfCancellationRequested();
        int index = PdfRasterImageVerification.BaseImageIndex(page, allowFlattenedAppearance);
        var image = fpdf_edit.FPDFPageGetObject(page, index) ?? throw new IOException("Prepared raster PDF image missing.");
        uint width = 0, height = 0;
        if (fpdf_edit.FPDFImageObjGetImagePixelSize(image, ref width, ref height) == 0 || width != proof.Width || height != proof.Height)
            throw new IOException("Prepared raster PDF pixel dimensions differ.");
        ulong expected = checked((ulong)proof.Width * (ulong)proof.Height * 3);
        if (expected is 0 or > MaximumPagePixels * 3 || fpdf_edit.FPDFImageObjGetImageDataDecoded(image, IntPtr.Zero, 0) != expected)
            throw new IOException("Prepared raster PDF sample length differs.");
        byte[] data = new byte[checked((int)expected)]; var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            if (fpdf_edit.FPDFImageObjGetImageDataDecoded(image, pin.AddrOfPinnedObject(), expected) != expected ||
                !StringComparer.Ordinal.Equals(Convert.ToHexString(SHA256.HashData(data)), proof.Sha256))
                throw new IOException("Prepared raster PDF sample identity differs.");
        }
        finally { pin.Free(); Array.Clear(data); }
        token.ThrowIfCancellationRequested();
    }
}
