using System.Globalization;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class SearchDocumentCodeSummaryTests
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private static SearchEditorOption Option(string value, string mode = "") =>
        new(7, "КодДокумента", new Dictionary<string, string> { ["value"] = value, ["mode"] = mode, ["future"] = "preserve" }, false);

    [Fact]
    public void SingleCodeUsesPlainSourcePrefixAndItalicEditableValue()
    {
        var result = SearchDocumentCodeSummaryFormatter.TryFormat(Option("666001"), Russian)!;
        Assert.Equal("документ имеет код: [", result.Prefix);
        Assert.Equal("]", result.Suffix); Assert.Equal("документ имеет код: [666001]", result.Caption);
        var code = Assert.Single(result.LinkParts); Assert.Equal("666001", code.Text); Assert.True(code.Italic);
    }

    [Theory]
    [InlineData("", " или ")]
    [InlineData("or", " или ")]
    [InlineData("AND", " и ")]
    public void MultiCodePreservesOrderDuplicatesAndConjunctionRoles(string mode, string separator)
    {
        var result = SearchDocumentCodeSummaryFormatter.TryFormat(Option("666002,666001,666002", mode), Russian)!;
        Assert.Equal("документы с кодами: [", result.Prefix);
        Assert.Equal("666002" + separator + "666001" + separator + "666002", result.LinkText);
        Assert.Equal(new[] { true, false, true, false, true }, result.LinkParts.Select(part => part.Italic));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("001")]
    [InlineData("bad")]
    [InlineData("666001, bad")]
    [InlineData("666001,,666002")]
    [InlineData("666001 ")]
    public void InvalidCodesKeepExistingGenericFallbackAndLiteralAttributes(string value)
    {
        var option = Option(value); var before = option.Attributes.ToArray();
        Assert.Null(SearchDocumentCodeSummaryFormatter.TryFormat(option, Russian)); Assert.Equal(before, option.Attributes);
    }

    [Fact]
    public void UnknownCriterionOrModeKeepsGenericPresentation()
    {
        Assert.Null(SearchDocumentCodeSummaryFormatter.TryFormat(Option("666001") with { Name = "FutureCriterion" }, Russian));
        Assert.Null(SearchDocumentCodeSummaryFormatter.TryFormat(Option("666001", "future"), Russian));
    }

    [Fact]
    public void FormattingDoesNotMutateOptionIdentityFixedFlagOrRawXml()
    {
        const string xml = "<Options future='keep'><Option name='КодДокумента' value='666002,666001' mode='and' fixed='true' future='raw'/></Options>";
        var editor = new SearchCriteriaXmlEditor(new DocView.Infrastructure.LegacySearchXmlAdapter());
        var document = editor.Read(xml); var option = Assert.Single(document.Options); var attributes = option.Attributes.ToArray();
        var result = SearchDocumentCodeSummaryFormatter.TryFormat(option, Russian);
        Assert.NotNull(result); Assert.Equal(xml, document.Xml); Assert.Equal(attributes, option.Attributes);
        Assert.Equal(0, option.Index); Assert.True(option.Fixed);
    }

    [Fact]
    public void LongDisplayIsBoundedWithoutTruncatingTheOriginalChoice()
    {
        string value = string.Join(',', Enumerable.Range(666001, 100)); var option = Option(value);
        var result = SearchDocumentCodeSummaryFormatter.TryFormat(option, Russian)!;
        Assert.True(result.LinkText.Length <= 160); Assert.EndsWith("…", result.LinkText);
        Assert.Equal(value, option.Attributes["value"]); Assert.Equal("preserve", option.Attributes["future"]);
    }
}
