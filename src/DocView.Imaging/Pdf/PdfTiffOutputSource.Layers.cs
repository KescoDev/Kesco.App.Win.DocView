using System.Collections.Immutable;
using System.Globalization;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Канонические заметки PDF DocView, сохранённые редактируемыми записями Wang либо отдельно включаемые в пиксели TIFF.</summary>
internal sealed partial class PdfTiffOutputSource
{
    /// <summary>Объединяет только исходные поддерживаемые профили, явные цели, удаления и новые заметки; посторонние сохраняемые данные вызывают отказ.</summary>
    private static ImmutableArray<NativeAnnotationEdit> ResolveLayers(FpdfPageT page, NativeOutputPage intent,
        NativeConvertedLayerBudget budget, PdfRasterWindow window, CancellationToken token)
    {
        int count = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (count is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        if (intent.Annotations == NativeAnnotationOutput.Remove) return [];
        var removed = intent.RemovedOrdinals.IsDefaultOrEmpty ? [] : intent.RemovedOrdinals.ToHashSet();
        if (removed.Any(ordinal => ordinal >= count)) throw new FileMetadataMismatchException();
        var edits = intent.Edits.IsDefaultOrEmpty ? [] : intent.Edits.Where(edit => edit.SourceOrdinal is not null).ToDictionary(edit => edit.SourceOrdinal!.Value);
        if (edits.Keys.Any(ordinal => ordinal >= count || removed.Contains(ordinal))) throw new FileMetadataMismatchException();
        var geometry = PdfSourceGeometry.TryCreate(intent.Page) ?? throw new UnsupportedDocumentFeaturesException();
        var result = ImmutableArray.CreateBuilder<NativeAnnotationEdit>();
        for (int ordinal = 0; ordinal < count; ordinal++)
        {
            token.ThrowIfCancellationRequested(); if (removed.Contains(ordinal)) continue;
            var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new FileMetadataMismatchException();
            try
            {
                using var rect = new FS_RECTF_();
                if (fpdf_annot.FPDFAnnotGetRect(annotation, rect) == 0) throw new UnsupportedDocumentFeaturesException();
                var bounds = geometry.Normalize(rect.Left, rect.Bottom, rect.Right, rect.Top) ?? throw new UnsupportedDocumentFeaturesException();
                string? group = PdfAnnotationMetadataReader.ReadString(annotation, "T", AnnotationInspectionProtocol.MaximumLabelCharacters, true);
                string? text = PdfAnnotationMetadataReader.ReadString(annotation, "Contents", AnnotationInspectionProtocol.MaximumTextCharacters, true);
                var supported = PdfEditableAnnotation.TryRead(annotation, ordinal, bounds, group, text) ?? throw new UnsupportedDocumentFeaturesException();
                if (supported.NativeQuarterTurns != intent.Page.Pdf!.QuarterTurns) throw new UnsupportedDocumentFeaturesException();
                var mark = supported.Mark;
                int? time = CreationTime(annotation);
                NativeAnnotationEdit edit;
                if (edits.TryGetValue(ordinal, out var supplied))
                {
                    if (supplied.Kind != mark.Kind || supplied.IndexLabel != mark.IndexLabel ||
                        time is not null && supplied.CreationUnixSeconds is not null && supplied.CreationUnixSeconds != time)
                        throw new UnsupportedDocumentFeaturesException();
                    edit = supplied with { SourceOrdinal = null, CreationUnixSeconds = time ?? supplied.CreationUnixSeconds };
                }
                else
                {
                    edit = new(null, mark.Kind, mark.Bounds!, mark.Style!, mark.Group, mark.IndexLabel, mark.Text, time);
                    budget.Reserve(edit);
                }
                result.Add(Project(edit, intent, window));
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
        if (!intent.Edits.IsDefaultOrEmpty)
            foreach (var edit in intent.Edits.Where(edit => edit.SourceOrdinal is null)) result.Add(Project(edit, intent, window));
        if (result.Count > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        // Wang рисует в постоянном порядке числовых индексов. Перенумерация прежних меток PDF изменила бы идентификатор заметки.
        int? previous = null;
        foreach (var note in result)
        {
            if (!int.TryParse(note.IndexLabel, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ||
                previous is { } old && index < old) throw new UnsupportedDocumentFeaturesException();
            previous = index;
        }
        return result.ToImmutable();
    }

    /// <summary>Приводит к сетке только геометрию заметок целевого формата; исходные пункты, шрифты и текст остаются неизменными в источнике и черновике.</summary>
    private static NativeAnnotationEdit Project(NativeAnnotationEdit edit, NativeOutputPage intent, PdfRasterWindow window)
    {
        edit.Validate(); var bounds = edit.Bounds;
        if (edit.Group is null || bounds.X < 0 || bounds.Y < 0 || bounds.X + bounds.Width > intent.Page.Width ||
            bounds.Y + bounds.Height > intent.Page.Height) throw new UnsupportedDocumentFeaturesException();
        double left = Math.Floor(bounds.X * window.GridWidth / intent.Page.Width), right = Math.Ceiling((bounds.X + bounds.Width) * window.GridWidth / intent.Page.Width);
        double top = Math.Floor(bounds.Y * window.GridHeight / intent.Page.Height), bottom = Math.Ceiling((bounds.Y + bounds.Height) * window.GridHeight / intent.Page.Height);
        double stroke = edit.Style.LineWidth == 0 ? 0 : Math.Max(1, Math.Round(edit.Style.LineWidth * window.Dpi / 72, MidpointRounding.AwayFromZero));
        var result = edit with { SourceOrdinal = null, Bounds = new(left, top, right - left, bottom - top), Style = edit.Style with { LineWidth = stroke } };
        result.Validate(); return result;
    }

    /// <summary>Сохраняет только однозначное авторское время UTC; при отсутствии дату назначает средство записи Wang во время первой подготовки TIFF.</summary>
    private static int? CreationTime(FpdfAnnotationT annotation)
    {
        string? value = PdfAnnotationMetadataReader.ReadString(annotation, "CreationDate", 32, strict: true);
        if (value is null) return null;
        if (!DateTimeOffset.TryParseExact(value, "'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)) throw new UnsupportedDocumentFeaturesException();
        long seconds = parsed.ToUnixTimeSeconds();
        return seconds is > 0 and <= int.MaxValue ? (int)seconds : throw new UnsupportedDocumentFeaturesException();
    }
}
