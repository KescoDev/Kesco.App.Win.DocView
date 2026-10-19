using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Находит единственное базовое растровое изображение закрытой выходной страницы, допуская только Form оформления включённых слоёв.</summary>
/// <remarks>Only generated raster/explicit mono PDF/exact-JPEG output verification calls this, never arbitrary source PDF
/// inspection. Caller owns the loaded page and borrows objects until it closes. No recursive AP/image decode:
/// the existing Burn sentinel verifies appearances, while this bounded shape gate protects sample evidence.</remarks>
internal static class PdfRasterImageVerification
{
    /// <summary>Возвращает один заимствованный индекс изображения; Keep и Remove запрещают лишние объекты, Burn допускает одну объединённую Form.</summary>
    internal static int BaseImageIndex(FpdfPageT page, bool allowFlattenedAppearance)
    {
        int count = fpdf_edit.FPDFPageCountObjects(page);
        if (count < 1 || count > (allowFlattenedAppearance ? 2 : 1)) throw new IOException("Prepared raster PDF object count differs.");
        int imageIndex = -1;
        for (int index = 0; index < count; index++)
        {
            var item = fpdf_edit.FPDFPageGetObject(page, index) ?? throw new IOException("Prepared raster PDF object missing.");
            int kind = fpdf_edit.FPDFPageObjGetType(item);
            if (kind == 3 && imageIndex < 0) imageIndex = index;
            else if (kind != 5 || !allowFlattenedAppearance) throw new IOException("Prepared raster PDF object shape differs.");
        }
        return imageIndex >= 0 ? imageIndex : throw new IOException("Prepared raster PDF base image missing.");
    }
}
