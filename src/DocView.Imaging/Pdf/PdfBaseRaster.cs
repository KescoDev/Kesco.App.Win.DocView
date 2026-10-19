using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Владеет одной областью исходной сетки PDF без аннотаций для явного монохромного преобразования TIFF или PDF.</summary>
/// <remarks>Only initialized supervised native workers may create this synchronous resource. The caller
/// lends a page/document, observes cancellation around native calls and owns the external finite deadline.
/// PDFium normalizes source rotation/boxes before the supplied source-grid matrix. No viewport/cache,
/// source mutation, annotation filtering or permission is involved. At most 12M BGRx pixels are owned;
/// disposal destroys the native bitmap, while source/page handles remain with the borrower.</remarks>
internal sealed class PdfBaseRaster : IDisposable
{
    private FpdfBitmapT? bitmap;
    private PdfBaseRaster(FpdfBitmapT bitmap, PdfRasterWindow window) { this.bitmap = bitmap; Window = window; }

    /// <summary>Фактическое окно выборки источника; исходная обрезка в пунктах остаётся у вызывающей стороны.</summary>
    internal PdfRasterWindow Window { get; }
    /// <summary>Заимствует непрозрачный битмап BGRx до освобождения растра; владение не передаётся.</summary>
    internal FpdfBitmapT Bitmap => bitmap ?? throw new ObjectDisposedException(nameof(PdfBaseRaster));

    /// <summary>Использует прежнюю полную сетку SizeF/int и покрывающие края области без учёта DPI монитора и размера просмотра.</summary>
    internal static PdfRasterWindow Describe(NativeEditingPage page, PageRenderRegion crop)
    {
        if (PdfSourceGeometry.TryCreate(page) is null) throw new UnsupportedDocumentFeaturesException();
        var result = PdfRasterGeometry.Describe(page.Width, page.Height, crop);
        if (result.Width <= 0 || result.Height <= 0 || result.Pixels > PdfRasterSource.MaximumPagePixels)
            throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Передаёт отрисованную область после подтверждения фактических правил формата; аннотации не рисуются.</summary>
    internal static PdfBaseRaster Create(FpdfPageT page, NativeEditingPage prepared, PageRenderRegion crop, CancellationToken token)
    {
        var window = Describe(prepared, crop); token.ThrowIfCancellationRequested();
        var actual = PdfNativeGeometry.Read(page);
        if (actual.QuarterTurns != prepared.Pdf!.QuarterTurns || actual.EffectiveBox != prepared.Pdf.EffectiveBox ||
            fpdfview.FPDF_GetPageWidthF(page) != prepared.Width || fpdfview.FPDF_GetPageHeightF(page) != prepared.Height)
            throw new FileMetadataMismatchException();
        int objects = fpdf_edit.FPDFPageCountObjects(page), layers = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (objects is < 0 or > 16_384 || layers is < 0 or > AnnotationInspectionProtocol.MaximumMarks)
            throw new UnsupportedDocumentFeaturesException();
        var bitmap = fpdfview.FPDFBitmapCreateEx(window.Width, window.Height, 3, IntPtr.Zero, 0)
            ?? throw new IOException("PDF source bitmap allocation failed.");
        try
        {
            fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, window.Width, window.Height, 0xFFFFFFFF);
            using var matrix = new FS_MATRIX_
            {
                A = Single(window.GridWidth / prepared.Width),
                D = Single(window.GridHeight / prepared.Height),
                B = 0,
                C = 0,
                E = -window.Left,
                F = -window.Top
            };
            using var clip = new FS_RECTF_ { Left = 0, Top = 0, Right = window.Width, Bottom = window.Height };
            // Нулевые признаки исключают оформление аннотаций; правила заметок отдельно применяет владеющий модуль записи.
            fpdfview.FPDF_RenderPageBitmapWithMatrix(bitmap, page, matrix, clip, 0);
            token.ThrowIfCancellationRequested(); return new(bitmap, window);
        }
        catch { fpdfview.FPDFBitmapDestroy(bitmap); throw; }
    }

    /// <summary>Копирует заимствованное нормализованное окно BGR размером с плитку из области; целевой буфер принадлежит вызывающей стороне.</summary>
    internal unsafe void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        if (columns is < 1 or > 256 || rows is < 1 or > 256 || left < Window.Left || top < Window.Top ||
            left > Window.Left + Window.Width - columns || top > Window.Top + Window.Height - rows || target.Length < columns * rows * 3)
            throw new ArgumentException("Invalid PDF source-grid window.");
        var native = Bitmap; int stride = fpdfview.FPDFBitmapGetStride(native);
        var address = fpdfview.FPDFBitmapGetBuffer(native);
        if (address == IntPtr.Zero || stride != Window.Width * 4 || fpdfview.FPDFBitmapGetFormat(native) != 3 ||
            fpdfview.FPDFBitmapGetWidth(native) != Window.Width || fpdfview.FPDFBitmapGetHeight(native) != Window.Height)
            throw new FileMetadataMismatchException();
        var pixels = new ReadOnlySpan<byte>((void*)address, checked(stride * Window.Height));
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested(); int row = (top - Window.Top + y) * stride + (left - Window.Left) * 4;
            for (int x = 0; x < columns; x++) pixels.Slice(row + x * 4, 3).CopyTo(target.AsSpan((y * columns + x) * 3, 3));
        }
    }

    /// <summary>Отклоняет неверные масштабы матрицы float библиотеки до выделения растра и отрисовки PDFium.</summary>
    private static float Single(double value)
    {
        float result = (float)value;
        if (!double.IsFinite(value) || !float.IsFinite(result) || result <= 0) throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Уничтожает только память данной области; исходные страница, документ и буферы плиток TIFF имеют отдельных владельцев.</summary>
    public void Dispose() { if (bitmap is not { } value) return; bitmap = null; fpdfview.FPDFBitmapDestroy(value); }
}
