using System.Security.Cryptography;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Заменяет явно монохромную основу PDF исходными отсчётами прежней сетки без потерь, сохраняя отдельные слои аннотаций.</summary>
/// <remarks>Called by preview and output inside a supervised native worker, before note authoring/visibility/Burn.
/// Borrows an already initialized document/page; only the caller's private copy may be mutated. The caller
/// discards that copy on any failure. Owns a bounded native ROI bitmap, one hash row and an uninserted image;
/// original/source files, annotations and page geometry are not owned or changed. Native rendering has no
/// cooperative cancellation; the enclosing worker owns its finite deadline. No viewport/display cache is used.</remarks>
internal static class PdfMonochromePage
{
    private const int MaximumObjects = 16_384;

    /// <summary>Проверяет память области исходной сетки до системного и файлового доступа; дубликаты отдельно учитывает владелец запроса.</summary>
    internal static long PixelCount(NativeEditingPage page, PageRenderRegion crop) => PdfBaseRaster.Describe(page, crop).Pixels;

    /// <summary>Преобразует только основное содержимое по согласованным правилам до изменения размера; вызывающая сторона сохраняет возвращённое подтверждение RGB для повторного открытия закрытого файла.</summary>
    internal static PdfRasterSource.PixelProof Apply(FpdfDocumentT document, FpdfPageT page,
        NativeEditingPage prepared, PageRenderRegion crop, NativePixelColor color, CancellationToken token)
    {
        if (!NativePixelColorConversion.IsMonochrome(color)) throw new ArgumentException("No PDF monochrome conversion requested.");
        var window = PdfBaseRaster.Describe(prepared, crop); token.ThrowIfCancellationRequested();
        var geometry = PdfSourceGeometry.TryCreate(prepared) ?? throw new UnsupportedDocumentFeaturesException();
        var actual = PdfNativeGeometry.Read(page);
        // Import can materialize inherited dictionary entries; compare effective semantics rather than direct box presence.
        if (actual.QuarterTurns != prepared.Pdf!.QuarterTurns || actual.EffectiveBox != prepared.Pdf.EffectiveBox ||
            fpdfview.FPDF_GetPageWidthF(page) != prepared.Width || fpdfview.FPDF_GetPageHeightF(page) != prepared.Height)
            throw new FileMetadataMismatchException();
        int objects = fpdf_edit.FPDFPageCountObjects(page), layers = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (objects is < 0 or > MaximumObjects || layers is < 0 or > AnnotationInspectionProtocol.MaximumMarks)
            throw new UnsupportedDocumentFeaturesException();
        var image = fpdf_edit.FPDFPageObjNewImageObj(document) ?? throw new IOException("Mono PDF image allocation failed.");
        bool inserted = false;
        try
        {
            PdfRasterSource.PixelProof proof;
            using (var raster = PdfBaseRaster.Create(page, prepared, crop, token))
            {
                proof = Convert(raster.Bitmap, window, color, token);
                if (fpdf_edit.FPDFImageObjSetBitmap(null!, 0, image, raster.Bitmap) == 0)
                    throw new IOException("Mono PDF sample embedding failed.");
            }
            var bounds = new NativeAnnotationBounds(window.Left * prepared.Width / window.GridWidth,
                window.Top * prepared.Height / window.GridHeight, window.Width * prepared.Width / window.GridWidth,
                window.Height * prepared.Height / window.GridHeight);
            var placement = geometry.PlaceAppearance(bounds, 0);
            if (fpdf_edit.FPDFImageObjSetMatrix(image, placement.A * bounds.Width, placement.B * bounds.Width,
                placement.C * bounds.Height, placement.D * bounds.Height, placement.E, placement.F) == 0)
                throw new IOException("Mono PDF image placement failed.");
            RemoveBase(page, objects, token);
            fpdf_edit.FPDFPageInsertObject(page, image); inserted = true;
            if (fpdf_edit.FPDFPageCountObjects(page) != 1 || fpdf_edit.FPDFPageGenerateContent(page) == 0 ||
                fpdf_annot.FPDFPageGetAnnotCount(page) != layers || PdfNativeGeometry.Read(page) != actual)
                throw new IOException("Mono PDF retained page facts differ.");
            token.ThrowIfCancellationRequested(); return proof;
        }
        finally { if (!inserted) fpdf_edit.FPDFPageObjDestroy(image); }
    }

    /// <summary>Преобразует непрозрачные исходные отсчёты BGRx на месте, хешируя точный итоговый RGB одной очищенной управляемой строкой.</summary>
    private static unsafe PdfRasterSource.PixelProof Convert(FpdfBitmapT bitmap, PdfRasterWindow window,
        NativePixelColor color, CancellationToken token)
    {
        int rowBytes = checked(window.Width * 4), stride = fpdfview.FPDFBitmapGetStride(bitmap);
        var address = fpdfview.FPDFBitmapGetBuffer(bitmap);
        if (address == IntPtr.Zero || stride != rowBytes || fpdfview.FPDFBitmapGetFormat(bitmap) != 3 ||
            fpdfview.FPDFBitmapGetWidth(bitmap) != window.Width || fpdfview.FPDFBitmapGetHeight(bitmap) != window.Height)
            throw new IOException("Mono PDF bitmap geometry differs.");
        var pixels = new Span<byte>((void*)address, checked(stride * window.Height));
        byte[] row = new byte[checked(window.Width * 3)];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            for (int y = 0; y < window.Height; y++)
            {
                token.ThrowIfCancellationRequested(); var source = pixels.Slice(y * stride, rowBytes);
                for (int x = 0; x < window.Width; x++)
                {
                    if ((x & 4095) == 0) token.ThrowIfCancellationRequested();
                    int index = x * 4; byte value = NativePixelColorConversion.Convert(source[index + 2], source[index + 1], source[index], color);
                    source[index] = source[index + 1] = source[index + 2] = value; source[index + 3] = 255;
                    int target = x * 3; row[target] = row[target + 1] = row[target + 2] = value;
                }
                hash.AppendData(row);
            }
            token.ThrowIfCancellationRequested(); return new(window.Width, window.Height, System.Convert.ToHexString(hash.GetHashAndReset()));
        }
        finally { Array.Clear(row); }
    }

    /// <summary>Уничтожает каждый переданный исходный объект основы; заимствованные дескрипторы аннотаций и AP не меняются.</summary>
    private static void RemoveBase(FpdfPageT page, int count, CancellationToken token)
    {
        for (int index = count - 1; index >= 0; index--)
        {
            token.ThrowIfCancellationRequested();
            var item = fpdf_edit.FPDFPageGetObject(page, index) ?? throw new IOException("Mono PDF source object missing.");
            if (fpdf_edit.FPDFPageRemoveObject(page, item) == 0) throw new IOException("Mono PDF source object removal failed.");
            fpdf_edit.FPDFPageObjDestroy(item);
        }
    }

}
