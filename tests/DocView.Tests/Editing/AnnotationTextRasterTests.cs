using System.Diagnostics;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace DocView.Tests.Editing;

/// <summary>Native Skia typography checks for the shared TIFF preview/burn and PDF appearance layout.</summary>
public sealed class AnnotationTextRasterTests(ITestOutputHelper output)
{
    private static readonly NativeAnnotationBounds Bounds = new(0, 0, 512, 512);
    private static NativeAnnotationStyle Style(string family = "Courier New") =>
        new(0xffffffff, 0xff000000, 1, new(family, 12, 400, false, false, false));

    [Theory]
    [InlineData("", 8, 0, 96, 96)]
    [InlineData("AA", 6, 0, 96, 96)]
    [InlineData("AAAAAAAA", 8, 0, 96, 96)]
    [InlineData("AA", 6, 900, 96, 96)]
    [InlineData("AA", 6, 1800, 96, 96)]
    [InlineData("AA", 6, 2700, 96, 96)]
    [InlineData("AA", 6, 0, 150, 300)]
    public void TabsAdvanceToEightSpaceStopsThroughOrientationAndPhysicalDpi(string prefix, int spaces, int angle, double dpiX, double dpiY)
    {
        // Monospaced reference makes tab stops observable without calling the implementation's fitting/shaping helpers.
        var tab = Render(prefix + "\tX", angle: angle, dpiX: dpiX, dpiY: dpiY);
        var reference = Render(prefix + new string(' ', spaces) + "X", angle: angle, dpiX: dpiX, dpiY: dpiY);
        Assert.Contains(tab.Pixels, value => value < 200);
        int different = tab.Pixels.Zip(reference.Pixels).Count(pair => Math.Abs(pair.First - pair.Second) > 2);
        Assert.True(different < 20, $"Tab and explicit monospaced stop differ at {different} channel positions.");
    }

    [Fact]
    public void ParagraphSeparatorsUseTheSameLayoutAndKeepOriginalMetadata()
    {
        const string expected = "Текст\nאבג 123\nمرحبا";
        byte[] reference = Render(expected, family: "Arial").Pixels;
        foreach (string separator in new[] { "\r\n", "\r", "\u2028", "\u2029" })
        {
            string original = expected.Replace("\n", separator, StringComparison.Ordinal);
            var layer = new AnnotationRasterLayer(7, Bounds, Style("Arial"), Text: original);
            Assert.Equal(reference, Render(layer).Pixels);
            Assert.Equal(original, layer.Text);
        }
    }

    [Fact]
    public void MissingFontAndMissingGlyphAreExplicitFailures()
    {
        Assert.Throws<NotSupportedException>(() => Render("sample", family: "DocView-No-Such-Font-919733"));
        // Noncharacter has no glyph; silently replacing it would corrupt an authored note's visible meaning.
        Assert.Throws<NotSupportedException>(() => Render("\uFFFF", family: "Arial"));
        Assert.Contains(Render("recovered", family: "Arial").Pixels, value => value < 200);
    }

    [Fact]
    public void PdfAppearanceUsesVectorGlyphsAndRejectsUnembeddableMissingFamily()
    {
        var backend = new SkiaPdfAnnotationAppearance();
        const string text = "Текст\tאבג 123\nمرحبا (42)";
        var edit = new NativeAnnotationEdit(null, "Text", Bounds, Style("Arial"), Text: text);
        byte[] bytes = backend.Create(edit, default);
        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.Equal(512, page.Width); Assert.NotEmpty(page.Letters); Assert.Empty(page.GetImages());
        Assert.Equal(text, edit.Text);
        Assert.Throws<NotSupportedException>(() => backend.Create(edit with { Style = Style("DocView-No-Such-Font-919733") }, default));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => backend.Create(edit, cancelled.Token));
    }

    [Fact]
    public void LongNarrowNoteIsClippedAndDoesNotShapeTheWholeRemainderPerLine()
    {
        const string fragment = "abc אבג 123 ";
        string text = string.Concat(Enumerable.Repeat(fragment, 5000));
        var layer = new AnnotationRasterLayer(7, new(0, 0, 12, 512), Style("Arial"), Text: text);
        var watch = Stopwatch.StartNew();
        var frame = Render(layer);
        output.WriteLine($"{text.Length}-character narrow note: {watch.ElapsedMilliseconds} ms; {frame.Pixels.Length} frame bytes.");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Native typography deadline exceeded.");
        Assert.Contains(frame.Pixels, value => value < 200);
        for (int y = 0; y < 512; y++) Assert.Equal(255, frame.Pixels[(y * 512 + 20) * 4]);
    }

    private static PageFrame Render(string text, string family = "Courier New", int angle = 0, double dpiX = 96, double dpiY = 96)
        => Render(new(7, Bounds, Style(family), TextOrientation: angle, Text: text), dpiX, dpiY);

    private static PageFrame Render(AnnotationRasterLayer layer, double dpiX = 96, double dpiY = 96)
    {
        byte[] pixels = new byte[512 * 512 * 4]; Array.Fill(pixels, (byte)255);
        var frame = new PageFrame(1, 512, 512, pixels, 0);
        new SkiaAnnotationRasterizer().Draw(frame, new(new(1, 0, 0, 1, 0, 0), Bounds, dpiX, dpiY), [layer], default);
        return frame;
    }
}
