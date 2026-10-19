using DocView.Imaging.Contracts;
using HarfBuzzSharp;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace DocView.Imaging.Rasterization;

/// <summary>Ограниченные переносы и формирование глифов исходного текста аннотаций, независимые от WPF и системной подстановки шрифтов.</summary>
/// <remarks>Used by the sequential Skia compositor. Source text is immutable; layout uses grapheme boundaries,
/// explicit newlines and whitespace wrap opportunities. Every shaped prefix consumes a shared work budget,
/// preventing narrow boxes/long strings from producing quadratic unbounded native work. Paragraph UAX9 levels,
/// explicit script/direction shaping and eight-space tab stops are shared by TIF and PDF (DIV-103).</remarks>
internal static class AnnotationTextLayout
{
    /// <summary>Общий допуск формирования глифов одного кадра, не позволяющий неограниченно умножать предел каждой отметки.</summary>
    internal sealed class WorkBudget
    {
        private int remaining = 16 * 1024 * 1024;
        /// <summary>Учитывает определение источника и каждое измеренное представление глифов до системной работы; предел принадлежит кадру.</summary>
        internal void Charge(int characters)
        { if (characters < 0 || characters > remaining) throw new NotSupportedException("Annotation text work budget exceeded."); remaining -= characters; }
    }

    /// <summary>Рисует обрезанный текст шрифтом в пунктах с ориентацией исходной отметки и непрозрачным дополнительным цветом.</summary>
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
        float tabInterval = 0;
        if (layer.Text.Contains('\t'))
        {
            budget.Charge(8); tabInterval = ShapeRun("        ", Script.Common, Direction.LeftToRight, 0, font, shaper, token).Width;
            if (tabInterval <= 0) throw new NotSupportedException("Annotation tab metrics are unavailable.");
        }
        int saved = canvas.Save();
        try
        {
            int angle = layer.TextOrientation / 10;
            canvas.Translate(angle is 0 or 90 ? 0 : width, angle is 0 or 270 ? 0 : height); canvas.RotateDegrees(-angle);
            float baseline = -metrics.Ascent;
            // Разделяем только отдельное представление компоновки. CRLF — один перенос; разделители Unicode также завершают строки компоновки.
            foreach (string sourceParagraph in layer.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
                .Replace('\u2028', '\n').Replace('\u2029', '\n').Split('\n'))
            {
                token.ThrowIfCancellationRequested(); if (baseline + metrics.Ascent >= height) break;
                if (sourceParagraph.Length == 0) { baseline += lineHeight; continue; }
                var paragraph = new AnnotationBidiParagraph(sourceParagraph, budget, token);
                int position = 0;
                while (position < paragraph.Count && baseline + metrics.Ascent < height)
                {
                    token.ThrowIfCancellationRequested();
                    int end = Fit(paragraph, position, width, tabInterval, font, shaper, budget, token);
                    // Предпочитаем последний пробельный символ внутри поместившегося диапазона графем без потери исходных символов.
                    if (end < paragraph.Count)
                        for (int index = end - 1; index > position; index--)
                            if (paragraph.IsWhitespace(index)) { end = index + 1; break; }
                    var shaped = Shape(paragraph, position, end, tabInterval, font, shaper, budget, token, captureGlyphs: true);
                    foreach (var result in shaped.Glyphs!)
                    {
                        token.ThrowIfCancellationRequested(); if (result.Codepoints.Length == 0) continue;
                        using var builder = new SKTextBlobBuilder(); var run = builder.AllocateRawPositionedRun(font, result.Codepoints.Length, null);
                        for (int index = 0; index < result.Codepoints.Length; index++)
                        { run.Glyphs[index] = checked((ushort)result.Codepoints[index]); run.Positions[index] = result.Points[index]; }
                        using var blob = builder.Build(); if (blob is not null) canvas.DrawText(blob, 0, baseline, paint);
                    }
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

    /// <summary>Экспоненциальный, затем двоичный поиск начала строки ограничивает формирование глифов шириной строки вместо повторной обработки всего оставшегося абзаца.</summary>
    private static int Fit(AnnotationBidiParagraph paragraph, int position, float width, float tabInterval,
        SKFont font, SKShaper shaper, WorkBudget budget, CancellationToken token)
    {
        int available = paragraph.Count - position, lower = 0, upper = 1;
        while (true)
        {
            float measured = Shape(paragraph, position, position + upper, tabInterval, font, shaper, budget, token).Width;
            if (measured > width) break;
            lower = upper; if (upper == available) return paragraph.Count;
            upper = Math.Min(available, checked(upper * 2));
        }
        while (upper - lower > 1)
        {
            int mid = lower + (upper - lower) / 2;
            if (Shape(paragraph, position, position + mid, tabInterval, font, shaper, budget, token).Width <= width) lower = mid; else upper = mid;
        }
        // Одна слишком широкая графема обрезается прямоугольником отметки, а не разделяется или отбрасывается.
        return position + Math.Max(1, lower);
    }
    /// <summary>Визуальные смещения одной строки; измерение сразу освобождает каждый системный результат вместо копирования объединённого буфера глифов.</summary>
    private static ShapedLine Shape(AnnotationBidiParagraph paragraph, int begin, int end, float tabInterval,
        SKFont font, SKShaper shaper, WorkBudget budget, CancellationToken token, bool captureGlyphs = false)
    {
        token.ThrowIfCancellationRequested(); budget.Charge(paragraph.Characters(begin, end));
        List<SKShaper.Result>? glyphs = captureGlyphs ? [] : null; float x = 0;
        foreach (var run in paragraph.Runs(begin, end, token))
        {
            token.ThrowIfCancellationRequested();
            if (run.Tab)
            {
                if (tabInterval <= 0) throw new NotSupportedException("Annotation tab interval is unavailable.");
                x = (MathF.Floor(x / tabInterval) + 1) * tabInterval;
            }
            else
            {
                string value = paragraph.GlyphText(run);
                if (value.Length == 0) continue;
                var result = ShapeRun(value, run.Script, (run.Level & 1) == 0 ? Direction.LeftToRight : Direction.RightToLeft,
                    x, font, shaper, token);
                x += result.Width; glyphs?.Add(result);
            }
            if (!float.IsFinite(x) || x < 0) throw new NotSupportedException("Invalid annotation line advance.");
        }
        return new(x, glyphs);
    }

    /// <summary>Формирует глифы заимствованной строки с явным направлением абзаца; владеет и освобождает системный буфер до возврата управляемых глифов.</summary>
    private static SKShaper.Result ShapeRun(string text, Script script, Direction direction, float x,
        SKFont font, SKShaper shaper, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(text); buffer.GuessSegmentProperties(); buffer.Direction = direction; buffer.Script = script;
        var result = shaper.Shape(buffer, x, 0, font); token.ThrowIfCancellationRequested();
        if (!float.IsFinite(result.Width) || result.Width < 0 || result.Codepoints.Any(glyph => glyph is 0 or > ushort.MaxValue) ||
            result.Points.Any(point => !float.IsFinite(point.X) || !float.IsFinite(point.Y)))
            throw new NotSupportedException("Annotation glyph or shaping result is unsupported.");
        return result;
    }

    private sealed record ShapedLine(float Width, List<SKShaper.Result>? Glyphs);
}
