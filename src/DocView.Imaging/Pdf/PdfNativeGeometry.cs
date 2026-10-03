using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Worker-only reader of effective PDF bounds and distinct direct page-dictionary box entries.</summary>
/// <remarks>Preparation/annotation inspection borrow an already open native page. Effective bounds include
/// native inherited/default behavior; direct getters do not. Owns only its short-lived FS_RECTF allocation,
/// never changes page dictionaries or invents a missing source entry. Called in the isolated native process.</remarks>
internal static class PdfNativeGeometry
{
    /// <summary>Returns captured native facts needed to normalize/invert page coordinates exactly once.</summary>
    public static NativePdfPage Read(FpdfPageT page)
    {
        int turns = fpdf_edit.FPDFPageGetRotation(page);
        if (turns is < 0 or > 3) throw new InvalidDataException("Invalid native PDF rotation.");
        float left = 0, bottom = 0, right = 0, top = 0;
        NativePdfBox? media = fpdf_transformpage.FPDFPageGetMediaBox(page, ref left, ref bottom, ref right, ref top) != 0
            ? Box(left, bottom, right, top) : null;
        NativePdfBox? crop = fpdf_transformpage.FPDFPageGetCropBox(page, ref left, ref bottom, ref right, ref top) != 0
            ? Box(left, bottom, right, top) : null;
        using var effective = new FS_RECTF_();
        if (fpdfview.FPDF_GetPageBoundingBox(page, effective) == 0) throw new InvalidDataException("Missing effective PDF bounds.");
        return new(turns, media, crop, Box(effective.Left, effective.Bottom, effective.Right, effective.Top, requirePositive: true));
    }

    /// <summary>Retains finite direct raw values; only effective native geometry must be positive/nondegenerate.</summary>
    private static NativePdfBox Box(float left, float bottom, float right, float top, bool requirePositive = false)
    {
        if (!float.IsFinite(left) || !float.IsFinite(bottom) || !float.IsFinite(right) || !float.IsFinite(top) ||
            requirePositive && (right <= left || top <= bottom))
            throw new InvalidDataException("Invalid native PDF box.");
        return new(left, bottom, right, top);
    }
}
