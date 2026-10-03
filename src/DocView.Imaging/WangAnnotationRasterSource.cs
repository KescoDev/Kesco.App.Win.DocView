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
    internal static IEnumerable<AnnotationRasterLayer> Layers(WangAnnotationValues values, NativeAnnotationBounds visible, CancellationToken token)
    {
        if (values.Original.Issue != WangAnnotationEnvelopeIssue.None || values.Issues.Length != 0)
            throw new UnsupportedDocumentFeaturesException();
        foreach (var mark in values.Marks.OrderBy(mark => int.TryParse(mark.Index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : int.MaxValue))
        {
            token.ThrowIfCancellationRequested();
            if (mark.Issues.Length != 0 || mark.Attributes is not { } attributes) throw new UnsupportedDocumentFeaturesException();
            var raw = attributes.Bounds;
            var bounds = new NativeAnnotationBounds(raw.Left, raw.Top, (double)raw.Right - raw.Left, (double)raw.Bottom - raw.Top);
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
            yield return new(kind, bounds, new(attributes.PrimaryColor, attributes.SecondaryColor, attributes.LineWidth, font),
                rotation, mark.Text?.Orientation ?? 0, mark.Text?.Value, image);
        }
    }
}
