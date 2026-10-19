using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Явное включение допустимых статических исходных оформлений PDF в собственное содержимое изолированной страницы только в рабочем процессе.</summary>
/// <remarks>Called by PdfDocumentOutputWriter after explicit removals, before spatial edits. Caller owns
/// the one-page document and may discard it on any failure; this adapter owns every page/annotation/bitmap
/// handle and pin it creates. No whole-page raster replaces the PDF: bounded renditions only detect native
/// flatten mismatches. This sentinel is not a fidelity proof at every resolution. Native parsing/rendering
/// runs under the parent's finite worker job/deadline; cancellation is checked between native calls.
/// No output file, source mutation, script execution, author lookup or DB/save authority exists here.</remarks>
internal static class PdfAnnotationBurn
{
    private const ulong MaximumAppearanceBytes = 1024 * 1024, MaximumPageAppearanceBytes = 16 * 1024 * 1024;
    private const int MaximumPageObjects = 16384;
    private const int AllowedFlags = 4 | 64 | 128 | 512; // Print/read-only/locked/locked-contents do not alter normal-display placement.

    /// <summary>Проверяет поддержку сохранённых статических оформлений на заимствованной закрытой странице без растеризации основы и объединения слоёв.</summary>
    /// <remarks>Used by PDF-to-TIFF admission after applying explicit authoring/removals. Native AP probes
    /// retain the enclosing process memory/deadline protection. The caller owns the page and discards its
    /// copy afterwards; write still performs the actual geometry/rendition flatten sentinel.</remarks>
    internal static void Preflight(FpdfPageT page, int expectedAnnotations, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (expectedAnnotations == 0)
        {
            if (fpdf_annot.FPDFPageGetAnnotCount(page) != 0) throw new FileMetadataMismatchException();
            return;
        }
        ValidateAnnotations(page, expectedAnnotations, token);
    }

    /// <summary>Проверяет все сохранённые слои, однократно объединяет, перезагружает и проверяет геометрию и ограниченное точное представление до сериализации.</summary>
    internal static void Apply(FpdfDocumentT onePage, int expectedAnnotations, CancellationToken token)
    {
        if (expectedAnnotations == 0) return;
        token.ThrowIfCancellationRequested();
        if (fpdfview.FPDF_GetPageCount(onePage) != 1) throw new ArgumentException("Burn requires an isolated PDF page.");
        NativePdfPage original; byte[] before; (int Width, int Height) size;
        var page = fpdfview.FPDF_LoadPage(onePage, 0) ?? throw new FileMetadataMismatchException();
        try
        {
            original = PdfNativeGeometry.Read(page);
            ValidateBox(original.MediaBox);
            if (original.CropBox is not null) ValidateBox(original.CropBox);
            ValidateAnnotations(page, expectedAnnotations, token);
            size = PageProtocol.Fit(fpdfview.FPDF_GetPageWidthF(page), fpdfview.FPDF_GetPageHeightF(page), 1024, 1024);
            before = RenditionHash(page, size, includeAnnotations: true, token);
            token.ThrowIfCancellationRequested();
            if (fpdf_flatten.FPDFPageFlatten(page, 0) != 1) throw new UnsupportedDocumentFeaturesException();
            // Flatten может заменить MediaBox на CropBox. Восстанавливаем исходную семантику страницы перед дальнейшими
            // преобразованиями редактора; отсутствующая обрезка может стать явной, но не выдуманным форматом letter/A4 по умолчанию.
            var media = original.MediaBox!; var crop = original.CropBox ?? original.EffectiveBox;
            fpdf_transformpage.FPDFPageSetMediaBox(page, (float)media.Left, (float)media.Bottom, (float)media.Right, (float)media.Top);
            fpdf_transformpage.FPDFPageSetCropBox(page, (float)crop.Left, (float)crop.Bottom, (float)crop.Right, (float)crop.Top);
        }
        finally { fpdfview.FPDF_ClosePage(page); }

        token.ThrowIfCancellationRequested();
        // Перезагружаем вместо доверия устаревшим содержимому и списку аннотаций разобранной страницы до Flatten.
        page = fpdfview.FPDF_LoadPage(onePage, 0) ?? throw new FileMetadataMismatchException();
        try
        {
            var current = PdfNativeGeometry.Read(page);
            if (fpdf_annot.FPDFPageGetAnnotCount(page) != 0 || current.QuarterTurns != original.QuarterTurns ||
                current.EffectiveBox != original.EffectiveBox || current.MediaBox != original.MediaBox)
                throw new FileMetadataMismatchException();
            var after = RenditionHash(page, size, includeAnnotations: false, token);
            if (!before.AsSpan().SequenceEqual(after)) throw new UnsupportedDocumentFeaturesException();
        }
        finally { fpdfview.FPDF_ClosePage(page); }
    }

    /// <summary>Отклоняет возможности, которые объединение PDFium может скрыто пропустить; проверяет только ограниченные метаданные без журналирования и удержания декодированного текста AP.</summary>
    private static void ValidateAnnotations(FpdfPageT page, int expected, CancellationToken token)
    {
        int count = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (count != expected) throw new FileMetadataMismatchException();
        if (count is < 1 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        ulong totalBytes = 0; int totalObjects = 0;
        for (int ordinal = 0; ordinal < count; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new FileMetadataMismatchException();
            try
            {
                if (fpdf_annot.FPDFAnnotGetSubtype(annotation) is not (3 or 5 or 6 or 9 or 10 or 11 or 12 or 13 or 15) ||
                    (fpdf_annot.FPDFAnnotGetFlags(annotation) & ~AllowedFlags) != 0)
                    throw new UnsupportedDocumentFeaturesException();
                foreach (string key in new[] { "A", "AA", "AS", "OC", "CA", "BM", "Popup", "IRT" })
                    if (fpdf_annot.FPDFAnnotHasKey(annotation, key) != 0) throw new UnsupportedDocumentFeaturesException();
                using var rectangle = new FS_RECTF_();
                if (fpdf_annot.FPDFAnnotGetRect(annotation, rectangle) == 0) throw new UnsupportedDocumentFeaturesException();
                ValidateBox(new(rectangle.Left, rectangle.Bottom, rectangle.Right, rectangle.Top));
                ushort ignored = 0;
                // Назначение нулевой длины предотвращает выделение AP в управляемой памяти. Декодирование внешним кодом по-прежнему
                // защищено пределом памяти процесса обработчика; проверка API не является ограничением до декодирования.
                ulong bytes = fpdf_annot.FPDFAnnotGetAP(annotation, 0, ref ignored, 0);
                if (bytes <= 2 || bytes % 2 != 0 || bytes > MaximumAppearanceBytes ||
                    (totalBytes += bytes) > MaximumPageAppearanceBytes) throw new UnsupportedDocumentFeaturesException();
                int objects = fpdf_annot.FPDFAnnotGetObjectCount(annotation);
                if (objects is < 1 or > MaximumPageObjects || (totalObjects += objects) > MaximumPageObjects)
                    throw new UnsupportedDocumentFeaturesException();
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
    }

    private static void ValidateBox(NativePdfBox? box)
    {
        if (box is null || !double.IsFinite(box.Left) || !double.IsFinite(box.Bottom) || !double.IsFinite(box.Right) ||
            !double.IsFinite(box.Top) || box.Right <= box.Left || box.Top <= box.Bottom)
            throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Владеет не более чем одним непрозрачным буфером BGRA 1024×1024 и заимствованным системным битмапом; после вызова остаётся только закрытый хеш.</summary>
    private static byte[] RenditionHash(FpdfPageT page, (int Width, int Height) size, bool includeAnnotations, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var pixels = new byte[checked(size.Width * size.Height * 4)];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var bitmap = fpdfview.FPDFBitmapCreateEx(size.Width, size.Height, 4, pin.AddrOfPinnedObject(), size.Width * 4)
                ?? throw new IOException("PDF Burn verification surface unavailable.");
            try
            {
                fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, size.Width, size.Height, 0xffffffff);
                fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, size.Width, size.Height, 0, includeAnnotations ? 1 : 0);
            }
            finally { fpdfview.FPDFBitmapDestroy(bitmap); }
        }
        finally { pin.Free(); }
        token.ThrowIfCancellationRequested(); return SHA256.HashData(pixels);
    }
}
