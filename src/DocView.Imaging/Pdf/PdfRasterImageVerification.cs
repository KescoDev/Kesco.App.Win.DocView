using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Locates the only base raster image in a closed-output page, allowing just the native Burn appearance Form.</summary>
/// <remarks>Only generated raster/explicit mono PDF/exact-JPEG output verification calls this, never arbitrary source PDF
/// inspection. Caller owns the loaded page and borrows objects until it closes. No recursive AP/image decode:
/// the existing Burn sentinel verifies appearances, while this bounded shape gate protects sample evidence.</remarks>
internal static class PdfRasterImageVerification
{
    /// <summary>Returns one borrowed image index; Keep/Remove forbid extra objects and Burn allows one combined flatten Form.</summary>
    internal static int BaseImageIndex(FpdfPageT page, bool allowFlattenedAppearance, bool externalOverlay = false)
    {
        int count = fpdf_edit.FPDFPageCountObjects(page);
        int externalForms = externalOverlay ? 1 : 0;
        if (count < 1 + externalForms || count > 1 + externalForms + (allowFlattenedAppearance ? 1 : 0)) throw new IOException("Prepared raster PDF object count differs.");
        int imageIndex = -1;
        for (int index = 0; index < count; index++)
        {
            var item = fpdf_edit.FPDFPageGetObject(page, index) ?? throw new IOException("Prepared raster PDF object missing.");
            int kind = fpdf_edit.FPDFPageObjGetType(item);
            if (kind == 3 && imageIndex < 0) imageIndex = index;
            else if (kind != 5 || !allowFlattenedAppearance && !externalOverlay) throw new IOException("Prepared raster PDF object shape differs.");
        }
        return imageIndex >= 0 ? imageIndex : throw new IOException("Prepared raster PDF base image missing.");
    }
}
