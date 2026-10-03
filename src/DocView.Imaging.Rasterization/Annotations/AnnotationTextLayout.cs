using System.Buffers;
using System.Globalization;
using System.Text;
using DocView.Imaging.Contracts;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace DocView.Imaging.Rasterization;

/// <summary>Bounded source-text wrapping/shaping for annotation previews, independent of WPF and native font fallbacks.</summary>
/// <remarks>Used by the sequential Skia compositor. Source text is immutable; layout uses grapheme boundaries,
/// explicit newlines and whitespace wrap opportunities. Every shaped prefix consumes a shared work budget,
/// preventing narrow boxes/long strings from producing quadratic unbounded native work. Mixed-direction
/// paragraphs and control characters need a full bidi/tab-layout contract and currently fail explicitly.</remarks>
internal static class AnnotationTextLayout
{
    /// <summary>One frame's cumulative shaping admission, preventing per-mark limits from multiplying without bound.</summary>
    internal sealed class WorkBudget
    {
        private int remaining = 16 * 1024 * 1024;
        internal void Charge(int characters)
        { if (characters > remaining) throw new NotSupportedException("Annotation text work budget exceeded."); remaining -= characters; }
    }

    /// <summary>Draws clipped point-font text with the source mark's orientation and opaque secondary color.</summary>
    internal static void Draw(SKCanvas canvas, AnnotationRasterLayer layer, AnnotationRasterViewport viewport,
        float width, float height, WorkBudget budget, CancellationToken token, bool requireEditableEmbedding = false)
    {
        var value = layer.Style.Font;
        if (value is null || layer.Text is null || string.IsNullOrEmpty(value.Family) || value.Family.Length > 256 || value.Family.Contains('\0') ||
            !double.IsFinite(value.PointSize) || value.PointSize is <= 0 or > 4096 || value.Weight is < 0 or > 1000 ||
            viewport.DpiX is not (> 0 and <= 10000) || viewport.DpiY is not (> 0 and <= 10000))
            throw new NotSupportedException("Annotation font or physical resolution is unavailable.");
        using var style = new SKFontStyle(value.Weight >= 700 ? 700 : 400, 5, value.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        using var manager = SKFontManager.CreateDefault();
        using var typeface = manager.MatchFamily(value.Family, style) ?? throw new NotSupportedException("Annotation font is unavailable.");
        if (!string.Equals(typeface.FamilyName, value.Family, StringComparison.OrdinalIgnoreCase) ||
            typeface.IsBold != (value.Weight >= 700) || typeface.IsItalic != value.Italic)
            throw new NotSupportedException("Annotation font substitution is not supported.");
        if (requireEditableEmbedding) PdfFontEmbedding.EnsureEditableSubset(typeface);
        using var font = new SKFont(typeface, (float)(value.PointSize * viewport.DpiY.Value / 72));
        using var shaper = new SKShaper(typeface);
        using var paint = new SKPaint { Color = new SKColor(layer.Style.SecondaryColor | 0xff000000u), IsAntialias = true };
        var metrics = font.Metrics; float lineHeight = metrics.Descent - metrics.Ascent + metrics.Leading;
        if (!float.IsFinite(lineHeight) || lineHeight <= 0) throw new NotSupportedException("Invalid annotation font metrics.");
        int saved = canvas.Save();
        try
        {
            int angle = layer.TextOrientation / 10;
            canvas.Translate(angle is 0 or 90 ? 0 : width, angle is 0 or 270 ? 0 : height); canvas.RotateDegrees(-angle);
            float baseline = -metrics.Ascent;
            // Split only the detached layout view. CRLF is one paragraph break; the source string never changes.
            foreach (string paragraph in layer.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
            {
                token.ThrowIfCancellationRequested(); if (baseline + metrics.Ascent >= height) break;
                ValidateParagraph(paragraph);
                var starts = StringInfo.ParseCombiningCharacters(paragraph);
                if (starts.Length == 0) { baseline += lineHeight; continue; }
                int position = 0;
                while (position < starts.Length && baseline + metrics.Ascent < height)
                {
                    token.ThrowIfCancellationRequested();
                    int end = Fit(paragraph, starts, position, width, font, shaper, budget, token);
                    // Prefer the last whitespace within the fitted grapheme span, without dropping source characters.
                    if (end < starts.Length)
                        for (int index = end - 1; index > position; index--)
                            if (char.IsWhiteSpace(paragraph, starts[index])) { end = index + 1; break; }
                    string line = Slice(paragraph, starts, position, end);
                    var shaped = Shape(line, font, shaper, budget, token);
                    using var builder = new SKTextBlobBuilder(); var run = builder.AllocateRawPositionedRun(font, shaped.Codepoints.Length, null);
                    for (int index = 0; index < shaped.Codepoints.Length; index++)
                    { run.Glyphs[index] = checked((ushort)shaped.Codepoints[index]); run.Positions[index] = shaped.Points[index]; }
                    using var blob = builder.Build(); if (blob is not null) canvas.DrawText(blob, 0, baseline, paint);
                    if (value.Underline || value.Strikeout)
                    {
                        paint.StrokeWidth = Math.Max(1, font.Size / 16);
                        if (value.Underline) canvas.DrawLine(0, baseline + font.Size / 10, shaped.Width, baseline + font.Size / 10, paint);
                        if (value.Strikeout) canvas.DrawLine(0, baseline - font.Size / 3, shaped.Width, baseline - font.Size / 3, paint);
                    }
                    position = end; baseline += lineHeight;
                }
            }
        }
        finally { canvas.RestoreToCount(saved); }
    }

    /// <summary>Exponential then binary prefix search bounds shaping work by the line width instead of repeatedly shaping the full remaining paragraph.</summary>
    private static int Fit(string text, int[] starts, int position, float width, SKFont font, SKShaper shaper, WorkBudget budget, CancellationToken token)
    {
        int available = starts.Length - position, lower = 0, upper = 1;
        while (true)
        {
            float measured = Shape(Slice(text, starts, position, position + upper), font, shaper, budget, token).Width;
            if (measured > width) break;
            lower = upper; if (upper == available) return starts.Length;
            upper = Math.Min(available, checked(upper * 2));
        }
        while (upper - lower > 1)
        {
            int mid = lower + (upper - lower) / 2;
            if (Shape(Slice(text, starts, position, position + mid), font, shaper, budget, token).Width <= width) lower = mid; else upper = mid;
        }
        // A single overwide grapheme is clipped by the mark rectangle, never split or dropped.
        return position + Math.Max(1, lower);
    }
    private static string Slice(string text, int[] starts, int begin, int end) => text[starts[begin]..(end == starts.Length ? text.Length : starts[end])];
    private static SKShaper.Result Shape(string text, SKFont font, SKShaper shaper, WorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); budget.Charge(text.Length); var result = shaper.Shape(text, font);
        if (!float.IsFinite(result.Width) || result.Width < 0 || result.Codepoints.Any(glyph => glyph is 0 or > ushort.MaxValue) ||
            result.Points.Any(point => !float.IsFinite(point.X) || !float.IsFinite(point.Y)))
            throw new NotSupportedException("Annotation glyph or shaping result is unsupported.");
        return result;
    }
    /// <summary>Rejects malformed/control/mixed-direction input until a full bidi contract exists; never displays a guessed order.</summary>
    private static void ValidateParagraph(string paragraph)
    {
        bool rtl = false, ltr = false;
        for (int position = 0; position < paragraph.Length;)
        {
            if (Rune.DecodeFromUtf16(paragraph.AsSpan(position), out var rune, out int consumed) != OperationStatus.Done)
                throw new NotSupportedException("Malformed annotation Unicode.");
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format)
                throw new NotSupportedException("Annotation text control layout is unsupported.");
            if (Rune.IsLetter(rune))
            { if (rune.Value is >= 0x0590 and <= 0x08ff or >= 0xfb1d and <= 0xfdff or >= 0xfe70 and <= 0xfeff) rtl = true; else ltr = true; }
            position += consumed;
        }
        if (rtl && ltr) throw new NotSupportedException("Mixed-direction annotation layout requires bidi support.");
    }
}
