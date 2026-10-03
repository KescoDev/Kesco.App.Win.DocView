using System.Runtime.InteropServices;
using System.Text;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Worker-only bounded reader of PDF layer identities, Unicode labels/text and native rectangles.</summary>
/// <remarks>AnnotationInspectionDecoder lends an open page for one synchronous request inside the owned
/// native job/deadline. Each annotation/rectangle is disposed locally; the caller owns the page/document.
/// Returned managed metadata is private content, not logging state or an appearance-editing contract.
/// Original AP/resources/fonts remain in the immutable artifact; no JavaScript or embedded links execute.
/// Replaces the metadata part of legacy PdfAnnotationsExtensions without its partial GDI/JPEG renderer.</remarks>
internal static class PdfAnnotationMetadataReader
{
    private static readonly UnicodeEncoding StrictUnicode = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>Reads only the selected prepared page; complete bounded results precede transport publication.</summary>
    public static NativeAnnotationMark[] Read(FpdfPageT page, NativeEditingPage prepared)
    {
        ConfirmGeometry(page, prepared);
        int count = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (count is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        var geometry = PdfSourceGeometry.TryCreate(prepared);
        var marks = new NativeAnnotationMark[count]; int remaining = AnnotationInspectionProtocol.MaximumCharacters;
        for (int index = 0; index < count; index++)
        {
            var annotation = fpdf_annot.FPDFPageGetAnnot(page, index);
            if (annotation is null) { marks[index] = new(index, "Opaque"); continue; }
            try
            {
                int subtype = fpdf_annot.FPDFAnnotGetSubtype(annotation);
                string kind = subtype switch
                {
                    1 => "Note",
                    3 => "Text",
                    4 or 15 => "Line",
                    5 => "Frame",
                    9 => "Marker",
                    13 => "Image",
                    0 or 20 or 27 => "Opaque",
                    _ => "Other"
                };
                var group = ReadString(annotation, "T", Math.Min(remaining, AnnotationInspectionProtocol.MaximumLabelCharacters));
                remaining -= group?.Length ?? 0;
                var text = ReadString(annotation, "Contents", Math.Min(remaining, AnnotationInspectionProtocol.MaximumTextCharacters));
                remaining -= text?.Length ?? 0;
                NativeAnnotationBounds? bounds = null;
                if (geometry is not null)
                {
                    using var rectangle = new FS_RECTF_();
                    if (fpdf_annot.FPDFAnnotGetRect(annotation, rectangle) != 0)
                        bounds = geometry.Normalize(rectangle.Left, rectangle.Bottom, rectangle.Right, rectangle.Top);
                }
                // A /Rect and Unicode string do not describe a complete AP/font/resource contract.
                marks[index] = new(index, kind, bounds, group, Text: text);
                AnnotationInspectionProtocol.Validate(marks[index]);
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
        return marks;
    }

    /// <summary>Probes before allocating and rejects over-budget strings rather than truncating native content.</summary>
    /// <remarks>The binding pins the supplied ushort array interior reference for the native call. A fresh
    /// bounded buffer avoids retaining private strings in a shared pool. Unknown types/invalid Unicode remain
    /// absent opaque metadata; original bytes are retained, never rewritten as empty text.</remarks>
    private static string? ReadString(FpdfAnnotationT annotation, string key, int maximumCharacters)
    {
        if (fpdf_annot.FPDFAnnotHasKey(annotation, key) == 0) return null;
        int valueType = fpdf_annot.FPDFAnnotGetValueType(annotation, key);
        if (valueType is not (3 or 4)) return null; // PDF_OBJECT_STRING or PDF_OBJECT_NAME only.
        ushort ignored = 0;
        ulong bytes = fpdf_annot.FPDFAnnotGetStringValue(annotation, key, ref ignored, 0);
        if (bytes < 2 || bytes % 2 != 0) return null;
        if (bytes > checked((ulong)(maximumCharacters + 1) * 2)) throw new UnsupportedDocumentFeaturesException();
        var buffer = new ushort[checked((int)(bytes / 2))];
        ulong actual = fpdf_annot.FPDFAnnotGetStringValue(annotation, key, ref buffer[0], bytes);
        if (actual != bytes || buffer[^1] != 0 || buffer.AsSpan(0, buffer.Length - 1).Contains((ushort)0)) return null;
        try { return StrictUnicode.GetString(MemoryMarshal.AsBytes(buffer.AsSpan(0, buffer.Length - 1))); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>Checks the native selected page against immutable preparation facts before projecting coordinates.</summary>
    private static void ConfirmGeometry(FpdfPageT page, NativeEditingPage prepared)
    {
        if (fpdfview.FPDF_GetPageWidthF(page) != prepared.Width || fpdfview.FPDF_GetPageHeightF(page) != prepared.Height ||
            PdfNativeGeometry.Read(page) != prepared.Pdf)
            throw new FileMetadataMismatchException();
    }
}
