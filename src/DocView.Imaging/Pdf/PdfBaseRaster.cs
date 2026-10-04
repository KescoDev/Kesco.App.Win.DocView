using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Owns one annotation-free PDF source-grid ROI for explicit TIFF or PDF monochrome conversion.</summary>
/// <remarks>Only initialized supervised native workers may create this synchronous resource. The caller
/// lends a page/document, observes cancellation around native calls and owns the external finite deadline.
/// PDFium normalizes source rotation/boxes before the supplied source-grid matrix. No viewport/cache,
/// source mutation, annotation filtering or permission is involved. At most 12M BGRx pixels are owned;
/// disposal destroys the native bitmap, while source/page handles remain with the borrower.</remarks>
internal sealed class PdfBaseRaster : IDisposable
{
    private FpdfBitmapT? bitmap;
    private PdfBaseRaster(FpdfBitmapT bitmap, SampleWindow window) { this.bitmap = bitmap; Window = window; }

    /// <summary>Source-grid dimensions only, shared by admission and conversion without allocating pixels.</summary>
    internal readonly record struct SampleWindow(int GridWidth, int GridHeight, int Left, int Top, int Width, int Height, int Dpi)
    {
        /// <summary>Native allocation charge; duplicate included pages count independently in the writer.</summary>
        internal long Pixels => (long)Width * Height;
    }

    /// <summary>Actual sampled source window; original point-space crop remains owned by the caller.</summary>
    internal SampleWindow Window { get; }
    /// <summary>Borrows the opaque BGRx bitmap until this raster is disposed; ownership cannot transfer.</summary>
    internal FpdfBitmapT Bitmap => bitmap ?? throw new ObjectDisposedException(nameof(PdfBaseRaster));

    /// <summary>Uses legacy SizeF/int full grid and covering ROI edges; no monitor DPI or preview size is consulted.</summary>
    internal static SampleWindow Describe(NativeEditingPage page, PageRenderRegion crop)
    {
        if (PdfSourceGeometry.TryCreate(page) is null) throw new UnsupportedDocumentFeaturesException();
        crop.ValidateWithin(page.Width, page.Height, integralPixels: false);
        var grid = StampGeometry.PdfPageSpace(page.Width, page.Height);
        int left = Math.Clamp((int)Math.Floor(crop.X * grid.Width / page.Width), 0, grid.Width);
        int top = Math.Clamp((int)Math.Floor(crop.Y * grid.Height / page.Height), 0, grid.Height);
        int right = Math.Clamp((int)Math.Ceiling((crop.X + crop.Width) * grid.Width / page.Width), 0, grid.Width);
        int bottom = Math.Clamp((int)Math.Ceiling((crop.Y + crop.Height) * grid.Height / page.Height), 0, grid.Height);
        var result = new SampleWindow(grid.Width, grid.Height, left, top, right - left, bottom - top, checked((int)grid.DpiX));
        if (result.Width <= 0 || result.Height <= 0 || result.Pixels > PdfRasterSource.MaximumPagePixels)
            throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Transfers a rendered ROI after confirming effective native semantics; no annotations are drawn.</summary>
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
            // Flags zero omit annotation appearances; note policy is applied separately by the owning writer.
            fpdfview.FPDF_RenderPageBitmapWithMatrix(bitmap, page, matrix, clip, 0);
            token.ThrowIfCancellationRequested(); return new(bitmap, window);
        }
        catch { fpdfview.FPDFBitmapDestroy(bitmap); throw; }
    }

    /// <summary>Copies a borrowed tile-sized normalized BGR window from this ROI; the caller owns the target buffer.</summary>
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

    /// <summary>Rejects invalid native float matrix scales before raster allocation can reach PDFium rendering.</summary>
    private static float Single(double value)
    {
        float result = (float)value;
        if (!double.IsFinite(value) || !float.IsFinite(result) || result <= 0) throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Destroys only this ROI allocation; source page/document and TIFF tile buffers have separate owners.</summary>
    public void Dispose() { if (bitmap is not { } value) return; bitmap = null; fpdfview.FPDFBitmapDestroy(value); }
}
