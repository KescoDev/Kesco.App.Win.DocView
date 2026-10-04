using System.Security.Cryptography;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Replaces an explicitly mono PDF base with lossless legacy-grid samples, retaining separate annotation layers.</summary>
/// <remarks>Called by preview and output inside a supervised native worker, before note authoring/visibility/Burn.
/// Borrows an already initialized document/page; only the caller's private copy may be mutated. The caller
/// discards that copy on any failure. Owns a bounded native ROI bitmap, one hash row and an uninserted image;
/// original/source files, annotations and page geometry are not owned or changed. Native rendering has no
/// cooperative cancellation; the enclosing worker owns its finite deadline. No viewport/display cache is used.</remarks>
internal static class PdfMonochromePage
{
    private const int MaximumObjects = 16_384;

    /// <summary>Checks the source-grid ROI allocation before native/file access; duplicates count independently at the request owner.</summary>
    internal static long PixelCount(NativeEditingPage page, PageRenderRegion crop) => Window(page, crop).Pixels;

    /// <summary>Converts only base content using DIV-091 before resampling; the caller keeps the returned RGB evidence for closed reopen.</summary>
    internal static PdfRasterSource.PixelProof Apply(FpdfDocumentT document, FpdfPageT page,
        NativeEditingPage prepared, PageRenderRegion crop, NativePixelColor color, CancellationToken token)
    {
        if (!NativePixelColorConversion.IsMonochrome(color)) throw new ArgumentException("No PDF monochrome conversion requested.");
        var window = Window(prepared, crop); token.ThrowIfCancellationRequested();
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
            var bitmap = fpdfview.FPDFBitmapCreateEx(window.Width, window.Height, 3, IntPtr.Zero, 0)
                ?? throw new IOException("Mono PDF bitmap allocation failed.");
            PdfRasterSource.PixelProof proof;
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
                // PDFium first maps native user space to normalized top-left points, including source rotation/box origin.
                // The supplied matrix therefore scales only that normalized space into this source-grid sample window.
                fpdfview.FPDF_RenderPageBitmapWithMatrix(bitmap, page, matrix, clip, 0);
                token.ThrowIfCancellationRequested(); proof = Convert(bitmap, window, color, token);
                if (fpdf_edit.FPDFImageObjSetBitmap(null!, 0, image, bitmap) == 0)
                    throw new IOException("Mono PDF sample embedding failed.");
            }
            finally { fpdfview.FPDFBitmapDestroy(bitmap); }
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

    /// <summary>Uses full-page SizeF/int legacy grid edges, outward ROI sampling and unchanged fractional output crop.</summary>
    private static SampleWindow Window(NativeEditingPage page, PageRenderRegion crop)
    {
        if (PdfSourceGeometry.TryCreate(page) is null) throw new UnsupportedDocumentFeaturesException();
        crop.ValidateWithin(page.Width, page.Height, integralPixels: false);
        var grid = StampGeometry.PdfPageSpace(page.Width, page.Height);
        int left = Math.Clamp((int)Math.Floor(crop.X * grid.Width / page.Width), 0, grid.Width);
        int top = Math.Clamp((int)Math.Floor(crop.Y * grid.Height / page.Height), 0, grid.Height);
        int right = Math.Clamp((int)Math.Ceiling((crop.X + crop.Width) * grid.Width / page.Width), 0, grid.Width);
        int bottom = Math.Clamp((int)Math.Ceiling((crop.Y + crop.Height) * grid.Height / page.Height), 0, grid.Height);
        var result = new SampleWindow(grid.Width, grid.Height, left, top, right - left, bottom - top);
        if (result.Width <= 0 || result.Height <= 0 || result.Pixels > PdfRasterSource.MaximumPagePixels)
            throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Converts native opaque BGRx samples inplace, hashing exact resulting RGB with one cleared managed row.</summary>
    private static unsafe PdfRasterSource.PixelProof Convert(FpdfBitmapT bitmap, SampleWindow window,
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

    /// <summary>Destroys each transferred original base object; borrowed annotation/AP handles remain untouched.</summary>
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

    /// <summary>Rejects invalid float ABI values before rendering or native matrix assignment.</summary>
    private static float Single(double value)
    {
        float result = (float)value;
        if (!double.IsFinite(value) || !float.IsFinite(result) || result <= 0) throw new UnsupportedDocumentFeaturesException();
        return result;
    }

    /// <summary>Immutable dimensions only; never owns native pixels or creates a cached page.</summary>
    private readonly record struct SampleWindow(int GridWidth, int GridHeight, int Left, int Top, int Width, int Height)
    {
        internal long Pixels => (long)Width * Height;
    }
}
