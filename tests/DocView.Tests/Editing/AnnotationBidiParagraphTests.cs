using System.Diagnostics;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;
using HarfBuzzSharp;
using Xunit.Abstractions;

namespace DocView.Tests.Editing;

/// <summary>Exercises the DocView line/grapheme adapter separately from the official scalar-level bidi corpus.</summary>
public sealed class AnnotationBidiParagraphTests(ITestOutputHelper output)
{
    private static AnnotationBidiParagraph Paragraph(string text) => new(text, new(), default);

    [Fact]
    public void MixedNumbersAndHebrewUseParagraphContextAndVisualRunOrder()
    {
        var paragraph = Paragraph("abc אבג 123");
        var runs = paragraph.Runs(0, paragraph.Count, default);
        Assert.Equal(new[] { "abc ", "123", "אבג " }, runs.Select(paragraph.GlyphText));
        Assert.Equal(new sbyte[] { 0, 2, 1 }, runs.Select(run => run.Level));
        Assert.Equal(Script.Hebrew, runs[^1].Script);
    }

    [Fact]
    public void WrappedLineResetsItsTrailingSpacesWithoutReResolvingTheParagraph()
    {
        var paragraph = Paragraph("אבג   ד");
        var runs = paragraph.Runs(0, 6, default);
        Assert.Equal(new[] { "אבג", "   " }, runs.Select(paragraph.GlyphText));
        Assert.Equal(new sbyte[] { 1, 0 }, runs.Select(run => run.Level));
        var final = Assert.Single(paragraph.Runs(6, 7, default));
        Assert.Equal(1, final.Level); Assert.Equal("ד", paragraph.GlyphText(final));
    }

    [Fact]
    public void CombiningSupplementaryAndJoinerSequencesRemainIndivisible()
    {
        const string source = "a\u0301👩\u200D💻Z";
        var paragraph = Paragraph(source);
        Assert.Equal(3, paragraph.Count);
        Assert.Equal("a\u0301", paragraph.GlyphText(Assert.Single(paragraph.Runs(0, 1, default))));
        Assert.Equal("👩\u200D💻", paragraph.GlyphText(Assert.Single(paragraph.Runs(1, 2, default))));
        Assert.Equal(source.Length, paragraph.Characters(0, paragraph.Count));
    }

    [Fact]
    public void IsolateControlsAffectLevelsButOnlyDirectionalControlsLeaveGlyphView()
    {
        const string source = "\u2067אב\u200Dג\u2069 X";
        var paragraph = Paragraph(source);
        var runs = paragraph.Runs(0, paragraph.Count, default);
        Assert.Contains(runs, run => run.Level % 2 == 1);
        string glyphs = string.Concat(runs.OrderBy(run => run.Begin).Select(paragraph.GlyphText));
        Assert.Equal("אב\u200Dג X", glyphs);
        Assert.Equal(source.Length, paragraph.Characters(0, paragraph.Count));
    }

    [Fact]
    public void TabsAreSeparateAdvancesAndNeverMergeIntoShapedRuns()
    {
        var paragraph = Paragraph("\tאב\tX\t");
        var runs = paragraph.Runs(0, paragraph.Count, default);
        Assert.Equal(3, runs.Count(run => run.Tab));
        Assert.All(runs.Where(run => run.Tab), run => Assert.Equal("\t", paragraph.GlyphText(run)));
        Assert.All(runs.Where(run => !run.Tab), run => Assert.DoesNotContain('\t', paragraph.GlyphText(run)));
    }

    [Theory]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    [InlineData(0)]
    [InlineData(0x1F)]
    public void MalformedUtf16AndUnsupportedControlsFailWithoutReplacement(int codeUnit)
        // CLR attribute strings serialize invalid surrogates as replacements: construct the actual input at runtime.
        => Assert.Throws<NotSupportedException>(() => Paragraph(new string((char)codeUnit, 1)));

    [Fact]
    public void CancellationAndSharedWorkBudgetAreObservedBeforeNativeLayout()
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new AnnotationBidiParagraph("abc", new(), cancelled.Token));
        var budget = new AnnotationTextLayout.WorkBudget(); budget.Charge(16 * 1024 * 1024);
        Assert.Throws<NotSupportedException>(() => new AnnotationBidiParagraph("abc", budget, default));
        var paragraph = Paragraph("אבג");
        Assert.ThrowsAny<OperationCanceledException>(() => paragraph.Runs(0, 3, cancelled.Token));
        Assert.Equal(3, paragraph.Count);
    }

    [Fact]
    public void MaximumAdmittedParagraphIsBoundedAndOverLimitFails()
    {
        string text = new('a', AnnotationInspectionProtocol.MaximumTextCharacters);
        var watch = Stopwatch.StartNew();
        var paragraph = Paragraph(text);
        Assert.Equal(text.Length, paragraph.Count);
        Assert.Single(paragraph.Runs(0, paragraph.Count, default));
        output.WriteLine($"{text.Length} UTF-16 characters resolved in {watch.ElapsedMilliseconds} ms.");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Paragraph resolution deadline exceeded.");
        Assert.Throws<NotSupportedException>(() => Paragraph(text + "a"));
    }
}
