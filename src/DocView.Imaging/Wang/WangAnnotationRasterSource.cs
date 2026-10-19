using System.Globalization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Отложенно выдаёт упорядоченные исходные примитивы из собственного проверенного тега Wang; декодируется только DIB видимого слоя.</summary>
/// <remarks>The caller retains the immutable values/envelope through enumeration. No original records are
/// changed or dropped from output, and no text/group/file content enters logs. Parsing capability and
/// raster capability are distinct: unknown records/encoding remain an explicit unsupported rendition.
/// Producer-owned decoded image references are released when enumeration advances; backend borrows only.</remarks>
internal static class WangAnnotationRasterSource
{
    internal static IEnumerable<AnnotationRasterLayer> Layers(WangAnnotationValues values, NativeAnnotationBounds visible,
        AnnotationRenderPlan? plan, int pageWidth, int pageHeight, CancellationToken token)
    {
        if (values.Original.Issue != WangAnnotationEnvelopeIssue.None)
            throw new UnsupportedDocumentFeaturesException() { Diagnostic = new("WangEnvelope", "EnvelopeRejected",
                values.Original.Issue.ToString(), Expected: values.Original.Issue == WangAnnotationEnvelopeIssue.UnsupportedHeader ? WangAnnotationEnvelope.SupportedHeader : null,
                Actual: values.Original.Issue == WangAnnotationEnvelopeIssue.UnsupportedHeader ? values.Original.Header : values.Original.OriginalLength,
                CodePage: values.SourceCodePage) { WangBounds = values.Original.FailureBounds,
                    WangHeader = values.Original.Header, WangIntegerWidth = values.Original.IntegerSize } };
        if (values.Issues.Length != 0)
        {
            var encodedField = values.Issues[0] == WangAnnotationValueIssue.UnsupportedEncoding
                ? values.DocumentRecords.FirstOrDefault(block => block.Name is "OiGroup" or "OiIndex" &&
                    WangAnnotationValueReader.HasDecodingFailure(values.Original.BorrowPayload(block).Span, values.SourceCodePage)) : null;
            throw new UnsupportedDocumentFeaturesException() { Diagnostic = new("WangValues", "DocumentValuesRejected",
                values.Issues[0].ToString(), Actual: values.Issues.Length, CodePage: values.SourceCodePage)
                { CodePageSource = values.UsedEncodingFallback ? "Utf8Fallback1251" : values.SourceCodePage > 0 ? "ExplicitArchiveProfile" : "Unknown",
                  EncodingField = encodedField?.Name, EncodedFieldBytes = encodedField?.DataLength } };
        }
        var removed = plan is null || plan.Removed.IsDefault ? [] : plan.Removed.ToHashSet();
        var edits = plan is null || plan.Edits.IsDefault ? [] : plan.Edits.Where(edit => edit.SourceOrdinal is not null).ToDictionary(edit => edit.SourceOrdinal!.Value);
        var originalOrdinals = values.Marks.Select(mark => mark.Ordinal).ToHashSet();
        if (removed.Any(ordinal => !originalOrdinals.Contains(ordinal)) || edits.Keys.Any(ordinal => !originalOrdinals.Contains(ordinal)))
            throw WangReadFailure.Refuse("WangRaster", "SourceOrdinalMismatch");
        var groups = plan is null || plan.Groups.IsDefault ? new HashSet<string>(StringComparer.Ordinal) : plan.Groups.ToHashSet(StringComparer.Ordinal);
        var selected = new List<(WangAnnotationMark? Source, NativeAnnotationEdit? Edit, string? Index, string? Group)>();
        foreach (var mark in values.Marks)
        {
            token.ThrowIfCancellationRequested(); if (removed.Contains(mark.Ordinal)) continue;
            edits.TryGetValue(mark.Ordinal, out var edit);
            if (edit is not null)
            {
                var projected = AnnotationInspectionDecoder.Project(mark, 1);
                if (!projected.CanEdit || projected.Kind != edit.Kind || projected.IndexLabel != edit.IndexLabel ||
                    projected.Group is not null && edit.Group is null) throw WangReadFailure.Refuse("WangRaster", "EditProjectionMismatch", mark: mark);
                if (edit.Bounds != projected.Bounds) Inside(edit.Bounds);
            }
            selected.Add((mark, edit, edit is null ? mark.Index : edit.IndexLabel, edit is null ? mark.Group : edit.Group));
        }
        if (plan is not null && !plan.Edits.IsDefault)
            foreach (var edit in plan.Edits.Where(edit => edit.SourceOrdinal is null))
            { token.ThrowIfCancellationRequested(); Inside(edit.Bounds); selected.Add((null, edit, edit.IndexLabel, edit.Group)); }
        if (selected.Count > AnnotationInspectionProtocol.MaximumMarks) throw WangReadFailure.Refuse("WangRaster", "MarkBudgetExceeded",
            expected: AnnotationInspectionProtocol.MaximumMarks, actual: selected.Count);
        long characters = 0;
        foreach (var item in selected)
        {
            characters += (item.Index?.Length ?? 0) + (item.Group?.Length ?? 0) +
                (item.Edit is { } edited ? (edited.Text?.Length ?? 0) + (edited.Style.Font?.Family.Length ?? 0) :
                    (item.Source?.Text?.Value?.Length ?? 0) + (item.Source?.Attributes?.Font.Face?.Length ?? 0));
            if (characters > AnnotationInspectionProtocol.MaximumCharacters) throw WangReadFailure.Refuse("WangRaster", "CharacterBudgetExceeded",
                expected: AnnotationInspectionProtocol.MaximumCharacters, actual: characters);
        }
        foreach (var item in selected.OrderBy(item => int.TryParse(item.Index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : int.MaxValue))
        {
            token.ThrowIfCancellationRequested();
            if (plan is not null && !(plan.Mode switch
            { "All" => true, "Hidden" => false, "CurrentGroup" => item.Group == plan.CurrentGroup, "SelectedGroups" => item.Group is { } group && groups.Contains(group), _ => false })) continue;
            if (item.Source is not { } mark)
            {
                var added = item.Edit!;
                yield return new(Kind(added.Kind), added.Bounds, added.Style, Text: added.Text); continue;
            }
            if (mark.Issues.Length != 0) throw WangReadFailure.Refuse("WangValues", "MarkValuesRejected", mark.Issues[0].ToString(),
                mark, values.SourceCodePage, actual: mark.Issues.Length);
            if (mark.Attributes is not { } attributes) throw WangReadFailure.Refuse("WangValues", "MissingMarkAttributes", mark: mark);
            var raw = attributes.Bounds;
            var bounds = item.Edit?.Bounds ?? new NativeAnnotationBounds(raw.Left, raw.Top, (double)raw.Right - raw.Left, (double)raw.Bottom - raw.Top);
            if (bounds.Width <= 0 || bounds.Height <= 0) throw WangReadFailure.Refuse("WangRaster", "InvalidMarkBounds", mark: mark);
            if (bounds.X >= visible.X + visible.Width || bounds.X + bounds.Width <= visible.X ||
                bounds.Y >= visible.Y + visible.Height || bounds.Y + bounds.Height <= visible.Y) continue;
            int rotation = mark.Rotation?.Rotation ?? 1;
            if (rotation is < 1 or > 8) throw WangReadFailure.Refuse("WangRaster", "UnsupportedMarkRotation", mark: mark, actual: rotation);
            var originalFont = attributes.Font;
            NativeAnnotationFont? font = null;
            if (!string.IsNullOrEmpty(originalFont.Face) && originalFont.Height is > 0 and <= 4096 && originalFont.Weight is >= 0 and <= 1000)
                font = new(originalFont.Face, originalFont.Height, originalFont.Weight, originalFont.Italic == 1, originalFont.Underline == 1, originalFont.Strikeout == 1);
            uint kind = attributes.Kind is 1 or 2 or 5 or 6 or 7 or 10 ? attributes.Kind : 0;
            if (kind is 7 or 10 && font is null) throw WangReadFailure.Refuse("WangRaster", "FontUnavailableOrOutOfBounds",
                mark: mark, codePage: values.SourceCodePage, actual: originalFont.Height);
            if (kind is 7 or 10 && mark.Text?.Value is null) throw WangReadFailure.Refuse("WangRaster", "TextUnavailable",
                mark: mark, codePage: values.SourceCodePage);
            var dib = mark.NamedRecords.SingleOrDefault(record => record.Name == "OiDIB");
            AnnotationRasterImage? image = null;
            if (dib is not null)
                try { image = WangDibDecoder.Decode(values.Original.BorrowPayload(dib), token); }
                catch (UnsupportedDocumentFeaturesException error) when (error.Diagnostic is not null)
                { throw new UnsupportedDocumentFeaturesException() { Diagnostic = error.Diagnostic with { MarkOrdinal = mark.Ordinal, MarkKind = attributes.Kind, CodePage = values.SourceCodePage } }; }
            // Источник рисует встроенный DIB после известного примитива; известные ветви линий и прочих объектов не имеют
            // независимой отрисовки в этом прежнем пути. Пометка изображения без встроенных байтов неполна.
            if (kind is 1 or 2 && image is null) throw WangReadFailure.Refuse("WangRaster", "EmbeddedDibMissing", mark: mark);
            yield return new(kind, bounds, item.Edit?.Style ?? new(attributes.PrimaryColor, attributes.SecondaryColor, attributes.LineWidth, font),
                rotation, mark.Text?.Orientation ?? 0, item.Edit is null ? mark.Text?.Value : item.Edit.Text, image);
        }

        void Inside(NativeAnnotationBounds bounds)
        {
            if (bounds.X < 0 || bounds.Y < 0 || bounds.Width <= 0 || bounds.Height <= 0 ||
                bounds.X + bounds.Width > pageWidth || bounds.Y + bounds.Height > pageHeight) throw WangReadFailure.Refuse("WangRaster", "EditedBoundsOutsidePage");
        }
    }
    private static uint Kind(string value) => value switch
    { "Frame" => 5, "Marker" => 6, "Text" => 7, "Note" => 10, _ => throw new UnsupportedDocumentFeaturesException() };
}
