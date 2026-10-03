using System.Globalization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Produces ordered source primitives lazily from one owned checked Wang tag; only the visible layer's DIB is decoded.</summary>
/// <remarks>The caller retains the immutable values/envelope through enumeration. No original records are
/// changed or dropped from output, and no text/group/file content enters logs. Parsing capability and
/// raster capability are distinct: unknown records/encoding remain an explicit unsupported rendition.
/// Producer-owned decoded image references are released when enumeration advances; backend borrows only.</remarks>
internal static class WangAnnotationRasterSource
{
    internal static IEnumerable<AnnotationRasterLayer> Layers(WangAnnotationValues values, NativeAnnotationBounds visible,
        AnnotationRenderPlan? plan, int pageWidth, int pageHeight, CancellationToken token)
    {
        if (values.Original.Issue != WangAnnotationEnvelopeIssue.None || values.Issues.Length != 0)
            throw new UnsupportedDocumentFeaturesException();
        var removed = plan is null || plan.Removed.IsDefault ? [] : plan.Removed.ToHashSet();
        var edits = plan is null || plan.Edits.IsDefault ? [] : plan.Edits.Where(edit => edit.SourceOrdinal is not null).ToDictionary(edit => edit.SourceOrdinal!.Value);
        var originalOrdinals = values.Marks.Select(mark => mark.Ordinal).ToHashSet();
        if (removed.Any(ordinal => !originalOrdinals.Contains(ordinal)) || edits.Keys.Any(ordinal => !originalOrdinals.Contains(ordinal)))
            throw new UnsupportedDocumentFeaturesException();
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
                    projected.Group is not null && edit.Group is null) throw new UnsupportedDocumentFeaturesException();
                if (edit.Bounds != projected.Bounds) Inside(edit.Bounds);
            }
            selected.Add((mark, edit, edit is null ? mark.Index : edit.IndexLabel, edit is null ? mark.Group : edit.Group));
        }
        if (plan is not null && !plan.Edits.IsDefault)
            foreach (var edit in plan.Edits.Where(edit => edit.SourceOrdinal is null))
            { token.ThrowIfCancellationRequested(); Inside(edit.Bounds); selected.Add((null, edit, edit.IndexLabel, edit.Group)); }
        if (selected.Count > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        long characters = 0;
        foreach (var item in selected)
        {
            characters += (item.Index?.Length ?? 0) + (item.Group?.Length ?? 0) +
                (item.Edit is { } edited ? (edited.Text?.Length ?? 0) + (edited.Style.Font?.Family.Length ?? 0) :
                    (item.Source?.Text?.Value?.Length ?? 0) + (item.Source?.Attributes?.Font.Face?.Length ?? 0));
            if (characters > AnnotationInspectionProtocol.MaximumCharacters) throw new UnsupportedDocumentFeaturesException();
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
            if (mark.Issues.Length != 0 || mark.Attributes is not { } attributes) throw new UnsupportedDocumentFeaturesException();
            var raw = attributes.Bounds;
            var bounds = item.Edit?.Bounds ?? new NativeAnnotationBounds(raw.Left, raw.Top, (double)raw.Right - raw.Left, (double)raw.Bottom - raw.Top);
            if (bounds.Width <= 0 || bounds.Height <= 0) throw new UnsupportedDocumentFeaturesException();
            if (bounds.X >= visible.X + visible.Width || bounds.X + bounds.Width <= visible.X ||
                bounds.Y >= visible.Y + visible.Height || bounds.Y + bounds.Height <= visible.Y) continue;
            int rotation = mark.Rotation?.Rotation ?? 1;
            if (rotation is < 1 or > 8) throw new UnsupportedDocumentFeaturesException();
            var originalFont = attributes.Font;
            NativeAnnotationFont? font = null;
            if (!string.IsNullOrEmpty(originalFont.Face) && originalFont.Height is > 0 and <= 4096 && originalFont.Weight is >= 0 and <= 1000)
                font = new(originalFont.Face, originalFont.Height, originalFont.Weight, originalFont.Italic == 1, originalFont.Underline == 1, originalFont.Strikeout == 1);
            uint kind = attributes.Kind is 1 or 2 or 5 or 6 or 7 or 10 ? attributes.Kind : 0;
            if (kind is 7 or 10 && (font is null || mark.Text?.Value is null)) throw new UnsupportedDocumentFeaturesException();
            var dib = mark.NamedRecords.SingleOrDefault(record => record.Name == "OiDIB");
            AnnotationRasterImage? image = dib is null ? null : WangDibDecoder.Decode(values.Original.BorrowPayload(dib), token);
            // Source draws the embedded DIB after the known primitive; known line/other branches have no
            // independent drawing in this legacy path. An image mark without embedded bytes is incomplete.
            if (kind is 1 or 2 && image is null) throw new UnsupportedDocumentFeaturesException();
            yield return new(kind, bounds, item.Edit?.Style ?? new(attributes.PrimaryColor, attributes.SecondaryColor, attributes.LineWidth, font),
                rotation, mark.Text?.Orientation ?? 0, item.Edit is null ? mark.Text?.Value : item.Edit.Text, image);
        }

        void Inside(NativeAnnotationBounds bounds)
        {
            if (bounds.X < 0 || bounds.Y < 0 || bounds.Width <= 0 || bounds.Height <= 0 ||
                bounds.X + bounds.Width > pageWidth || bounds.Y + bounds.Height > pageHeight) throw new UnsupportedDocumentFeaturesException();
        }
    }
    private static uint Kind(string value) => value switch
    { "Frame" => 5, "Marker" => 6, "Text" => 7, "Note" => 10, _ => throw new UnsupportedDocumentFeaturesException() };
}
