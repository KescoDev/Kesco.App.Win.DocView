using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Версионированные метаданные векторных заметок DocView, отдельные от стандартных полей автора и текста PDF.</summary>
/// <remarks>This profile grants format capability only, never authenticity or permission. Malformed or
/// foreign profiles stay non-editable and retain their native appearance. The captured creation orientation
/// survives page rotations; the authoring adapter retains it when moving/resizing or changing text/style.</remarks>
internal static class PdfEditableAnnotation
{
    private const string Key = "DocViewNote";
    private const int MaximumMetadataCharacters = 32768;
    private static readonly UnicodeEncoding Unicode = new(false, false, true);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 8,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Закрытыми являются только стиль и исходное размещение; Contents/T остаются стандартными совместимыми полями Unicode.</summary>
    private sealed record Profile(int Version, string Kind, NativeAnnotationStyle Style, string? IndexLabel,
        int NativeQuarterTurns, NativePdfBox NativeBounds);

    /// <summary>Поддерживаемые управляемые метаданные и исходная ориентация, а не разрешение и ресурс библиотеки.</summary>
    internal sealed record Supported(NativeAnnotationMark Mark, int NativeQuarterTurns);

    /// <summary>Распознаёт полные поддерживаемые метаданные без перезаписи неизвестных ключей и признания непрозрачного AP пустым.</summary>
    internal static Supported? TryRead(FpdfAnnotationT annotation, int ordinal, NativeAnnotationBounds bounds,
        string? group, string? text)
    {
        if (fpdf_annot.FPDFAnnotGetSubtype(annotation) != 13 || fpdf_annot.FPDFAnnotHasKey(annotation, Key) == 0) return null;
        try
        {
            string? value = PdfAnnotationMetadataReader.ReadString(annotation, Key, MaximumMetadataCharacters, strict: true);
            if (value is null) return null;
            var profile = JsonSerializer.Deserialize<Profile>(value, Options);
            if (profile is null || profile.Version != 1 || profile.NativeQuarterTurns is < 0 or > 3 ||
                fpdf_annot.FPDFAnnotGetFlags(annotation) != 4 || fpdf_annot.FPDFAnnotGetObjectCount(annotation) != 1)
                return null;
            foreach (string key in new[] { "A", "AA", "AS", "OC", "CA", "BM", "Popup", "IRT" })
                if (fpdf_annot.FPDFAnnotHasKey(annotation, key) != 0) return null;
            var form = fpdf_annot.FPDFAnnotGetObject(annotation, 0);
            if (form is null || fpdf_edit.FPDFPageObjGetType(form) != 5) return null;
            using var rectangle = new FS_RECTF_();
            if (fpdf_annot.FPDFAnnotGetRect(annotation, rectangle) == 0 ||
                profile.NativeBounds != new NativePdfBox(rectangle.Left, rectangle.Bottom, rectangle.Right, rectangle.Top)) return null;
            var result = new NativeAnnotationMark(ordinal, profile.Kind, bounds, group, profile.IndexLabel, profile.Style, text, CanEdit: true);
            AnnotationInspectionProtocol.Validate(result);
            return new(result, profile.NativeQuarterTurns);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or UnsupportedDocumentFeaturesException or ArgumentException)
        { return null; }
    }

    /// <summary>Записывает только поддерживаемый нами профиль и обычные подписи в закрытую аннотацию вызывающей стороны.</summary>
    internal static void Write(FpdfAnnotationT annotation, NativeAnnotationEdit edit, NativePdfBox nativeBounds, int pageTurns)
    {
        // Экранирование JSON не должно неявно подменять недопустимый суррогат в частных метаданных стиля и индекса.
        foreach (string? text in new[] { edit.Style.Font?.Family, edit.IndexLabel, edit.Group, edit.Text })
            if (text is not null) _ = Unicode.GetByteCount(text);
        var value = JsonSerializer.Serialize(new Profile(1, edit.Kind, edit.Style, edit.IndexLabel, pageTurns, nativeBounds), Options);
        if (value.Length > MaximumMetadataCharacters) throw new UnsupportedDocumentFeaturesException();
        SetString(annotation, Key, value);
        SetString(annotation, "T", edit.Group ?? string.Empty);
        SetString(annotation, "Contents", edit.Text ?? string.Empty);
        // Преобразование TIFF предоставляет исходный момент первого сохранения. Обычные правки не меняют существующую дату PDF.
        if (edit.CreationUnixSeconds is { } created) SetString(annotation, "CreationDate", CreationDate(created));
    }

    /// <summary>Проверяет сохранённые поля создания и оформление Form после закрытия и повторного открытия результата.</summary>
    /// <remarks>Pure page crop/rotation leave annotation Rect in original user space. This check deliberately
    /// uses those original coordinates and captured direction, not the later viewport or the output itself.
    /// It is a receipt integrity check, not independent-reader pixel/font fidelity acceptance.</remarks>
    internal static void Verify(FpdfAnnotationT annotation, NativeAnnotationEdit edit, NativePdfBox nativeBounds, int pageTurns)
    {
        var expectedBounds = new NativePdfBox((float)nativeBounds.Left, (float)nativeBounds.Bottom, (float)nativeBounds.Right, (float)nativeBounds.Top);
        string? value = PdfAnnotationMetadataReader.ReadString(annotation, Key, MaximumMetadataCharacters, strict: true);
        if (value is null || JsonSerializer.Deserialize<Profile>(value, Options) != new Profile(1, edit.Kind, edit.Style, edit.IndexLabel, pageTurns, expectedBounds) ||
            fpdf_annot.FPDFAnnotGetSubtype(annotation) != 13 || fpdf_annot.FPDFAnnotGetFlags(annotation) != 4 ||
            PdfAnnotationMetadataReader.ReadString(annotation, "T", AnnotationInspectionProtocol.MaximumLabelCharacters, true) != (edit.Group ?? string.Empty) ||
            PdfAnnotationMetadataReader.ReadString(annotation, "Contents", AnnotationInspectionProtocol.MaximumTextCharacters, true) != (edit.Text ?? string.Empty) ||
            fpdf_annot.FPDFAnnotGetObjectCount(annotation) != 1 || edit.CreationUnixSeconds is { } created &&
            PdfAnnotationMetadataReader.ReadString(annotation, "CreationDate", 32, true) != CreationDate(created))
            throw new FileMetadataMismatchException();
        var form = fpdf_annot.FPDFAnnotGetObject(annotation, 0);
        using var rect = new FS_RECTF_(); ushort ignored = 0;
        if (form is null || fpdf_edit.FPDFPageObjGetType(form) != 5 || fpdf_annot.FPDFAnnotGetAP(annotation, 0, ref ignored, 0) <= 2 ||
            fpdf_annot.FPDFAnnotGetRect(annotation, rect) == 0 || expectedBounds != new NativePdfBox(rect.Left, rect.Bottom, rect.Right, rect.Top))
            throw new FileMetadataMismatchException();
    }

    /// <summary>Сопоставляет сохранённое положительное время создания Wang стандартной однозначной дате PDF UTC без угадывания местного часового пояса.</summary>
    private static string CreationDate(int seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
        .ToString("'D:'yyyyMMddHHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Строгая передача UTF-16 владеет ограниченным буфером с завершающим нулём до возврата системной функции присваивания.</summary>
    private static void SetString(FpdfAnnotationT annotation, string key, string value)
    {
        if (value.Contains('\0')) throw new InvalidDataException("Invalid PDF annotation string.");
        byte[] bytes = Unicode.GetBytes(value + '\0');
        var words = new ushort[bytes.Length / 2]; Buffer.BlockCopy(bytes, 0, words, 0, bytes.Length);
        if (fpdf_annot.FPDFAnnotSetStringValue(annotation, key, ref words[0]) == 0)
            throw new InvalidDataException("PDF annotation metadata write failed.");
    }
}
