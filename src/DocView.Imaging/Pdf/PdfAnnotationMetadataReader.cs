using System.Runtime.InteropServices;
using System.Text;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Ограниченное чтение идентификаторов слоёв PDF, подписей и текста Unicode и исходных прямоугольников только рабочего процесса.</summary>
/// <remarks>AnnotationInspectionDecoder lends an open page for one synchronous request inside the owned
/// native job/deadline. Each annotation/rectangle is disposed locally; the caller owns the page/document.
/// Returned managed metadata is private content, not logging state or an appearance-editing contract.
/// Original AP/resources/fonts remain in the immutable artifact; no JavaScript or embedded links execute.
/// Replaces the metadata part of legacy PdfAnnotationsExtensions without its partial GDI/JPEG renderer.</remarks>
internal static class PdfAnnotationMetadataReader
{
    private static readonly UnicodeEncoding StrictUnicode = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>Читает только выбранную подготовленную страницу; полные ограниченные результаты предшествуют транспортной выдаче.</summary>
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
                // Только наш полный версионируемый профиль допускает редактирование; общих /Rect и /Contents недостаточно.
                marks[index] = bounds is not null &&
                    PdfEditableAnnotation.TryRead(annotation, index, bounds, group, text) is { } editable
                    ? editable.Mark : new(index, kind, bounds, group, Text: text);
                remaining -= (marks[index].IndexLabel?.Length ?? 0) + (marks[index].Style?.Font?.Family.Length ?? 0);
                if (remaining < 0) throw new UnsupportedDocumentFeaturesException();
                AnnotationInspectionProtocol.Validate(marks[index]);
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
        return marks;
    }

    /// <summary>Читает однозначную подпись автора для PdfAnnotationPreview; неверные поля вызывают ошибку, а не меняют принадлежность группе.</summary>
    /// <remarks>Caller lends the annotation handle and remaining character budget. A missing key is null;
    /// non-string/malformed Unicode is unsupported. Returned content is never logged or used for permission.</remarks>
    internal static string? ReadGroupForFiltering(FpdfAnnotationT annotation, int maximumCharacters) =>
        ReadString(annotation, "T", maximumCharacters, strict: true);

    /// <summary>Просмотр метаданных допускает непрозрачные значения; фильтрация требует однозначной фактической подписи автора.</summary>
    /// <remarks>Probes native UTF-16 size before allocation, verifies the second read and avoids shared
    /// pools containing private text. Strict filtering throws for invalid values; ordinary inspection
    /// retains opaque absence without rewriting source bytes. Caller owns the borrowed annotation.</remarks>
    internal static string? ReadString(FpdfAnnotationT annotation, string key, int maximumCharacters, bool strict = false)
    {
        if (fpdf_annot.FPDFAnnotHasKey(annotation, key) == 0) return null;
        int valueType = fpdf_annot.FPDFAnnotGetValueType(annotation, key);
        if (valueType is not (3 or 4) || strict && valueType != 3) return Invalid(); // Фильтрация требует фактического PDF_OBJECT_STRING.
        ushort ignored = 0;
        ulong bytes = fpdf_annot.FPDFAnnotGetStringValue(annotation, key, ref ignored, 0);
        if (bytes < 2 || bytes % 2 != 0) return Invalid();
        if (bytes > checked((ulong)(maximumCharacters + 1) * 2)) throw new UnsupportedDocumentFeaturesException();
        var buffer = new ushort[checked((int)(bytes / 2))];
        ulong actual = fpdf_annot.FPDFAnnotGetStringValue(annotation, key, ref buffer[0], bytes);
        if (actual != bytes || buffer[^1] != 0 || buffer.AsSpan(0, buffer.Length - 1).Contains((ushort)0)) return Invalid();
        try { return StrictUnicode.GetString(MemoryMarshal.AsBytes(buffer.AsSpan(0, buffer.Length - 1))); }
        catch (DecoderFallbackException) { return Invalid(); }

        string? Invalid() => strict ? throw new UnsupportedDocumentFeaturesException() : null;
    }

    /// <summary>Проверяет выбранную страницу библиотеки по неизменным сведениям подготовки до преобразования координат.</summary>
    private static void ConfirmGeometry(FpdfPageT page, NativeEditingPage prepared)
    {
        if (fpdfview.FPDF_GetPageWidthF(page) != prepared.Width || fpdfview.FPDF_GetPageHeightF(page) != prepared.Height ||
            PdfNativeGeometry.Read(page) != prepared.Pdf)
            throw new FileMetadataMismatchException();
    }
}
