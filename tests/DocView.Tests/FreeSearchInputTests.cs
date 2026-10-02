using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>DIV-016 preserves literal identifiers before interpretation; invalid free input still requires explicit review.</summary>
public sealed class FreeSearchInputTests
{
    [Theory]
    [InlineData("MOTOR-123", "MOTOR-123")]
    [InlineData("NoA-123", "NoA-123")]
    [InlineData("fromage", "fromage")]
    [InlineData("сотрудник", "сотрудник")]
    [InlineData("ABC№123", "ABC№123")]
    [InlineData("ABC#123", "ABC#123")]
    [InlineData("PreNo.123", "PreNo.123")]
    [InlineData("No.123", "123")]
    [InlineData("№MOTOR-123", "MOTOR-123")]
    [InlineData("#NoA-123", "NoA-123")]
    [InlineData("No.from", "from")]
    [InlineData("no.123", "no.123")]
    [InlineData("  от FROM oт Оt ot № No. # MOTOR-123  ", "MOTOR-123")]
    [InlineData("No. O'Brien_%[x]~", "O'Brien_%[x]~")]
    public void MarkersAndServiceWordsDoNotConsumePartsOfIdentifiers(string original, string expected)
    {
        var input = new FreeSearchInput(original);
        Assert.Equal(original, input.Original);
        Assert.Equal(expected, Assert.Single(input.Tokens, t => t.Kind == FreeSearchTokenKind.Term).Text);
        foreach (var token in input.Tokens) Assert.Equal(token.Text, original.Substring(token.Start, token.Length));
    }

    [Fact]
    public void WhitespaceAndSqlMetacharactersRemainOriginalWithoutInventingDateMeaning()
    {
        const string raw = "\tMOTOR-123\r\nNoA-123\u00a02026-10-01  00.00.2026  %_[]~'";
        var input = new FreeSearchInput(raw);
        Assert.Equal(raw, input.Original);
        Assert.Equal(new[] { "MOTOR-123", "NoA-123", "2026-10-01", "00.00.2026", "%_[]~'" }, input.Tokens.Select(x => x.Text));
        Assert.All(input.Tokens, t => Assert.Equal(FreeSearchTokenKind.Term, t.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("   ")]
    [InlineData("от from")]
    [InlineData("№ No. #")]
    public void NoEffectiveTermsCannotBecomeAnUnrestrictedQuery(string value) => Assert.Throws<ArgumentException>(() => new FreeSearchInput(value));

    [Fact]
    public void ComplexityBoundsAreCheckedBeforeAnyDatabaseLookup()
    {
        Assert.Throws<ArgumentException>(() => new FreeSearchInput(new string('x', 4001)));
        Assert.Equal(4000, new FreeSearchInput(new string('x', 4000)).Original.Length);
        Assert.Equal(128, new FreeSearchInput(string.Join(' ', Enumerable.Repeat("x", 128))).Tokens.Count);
        Assert.Throws<ArgumentException>(() => new FreeSearchInput(string.Join(' ', Enumerable.Repeat("x", 129))));
    }

    [Fact]
    public async Task XmlReviewUsesFixedTokensAndInvalidInputCannotSilentlyBroadenTheQuery()
    {
        var analyzer = new SearchXmlAnalyzer(new LegacySearchXmlAdapter());
        const string xml = "<Options><Option name=\"КодДокумента\" value=\"1\"/><Option name=\"СтрокаПоиска\" value=\"MOTOR-123 NoA-123\"/></Options>";
        var analysis = analyzer.Analyze(xml, new(2026, 10, 1));
        var free = analysis.Review.Single(r => r.FreeInput is not null);
        Assert.Equal("MOTOR-123 NoA-123", free.FreeInput!.Original);
        Assert.Null(free.Problem); Assert.Equal(2, analysis.Criteria.Count);
        var store = new SimulatedFoundSearchStore([new(1, "test", "type", "MOTOR-123", null), new(2, "test2", "type", "NoA-123", null)]);
        await using var controller = new FoundSearchViewModel(new(store, NullLogger<FoundSearchService>.Instance), analyzer);
        await controller.SearchAsync("2", FoundSearchMode.Replace);
        await controller.SearchXmlAsync(xml, FoundSearchMode.Replace);
        Assert.False(controller.CanConfirmXml); Assert.Equal(1, Assert.Single(controller.Items).DocumentId);
        Assert.Contains("MOTOR-123 | NoA-123", controller.XmlReview);
        await controller.SearchXmlAsync("<Options><Option name=\"КодДокумента\" value=\"2\"/><Option name=\"СтрокаПоиска\" value=\"от from\"/></Options>", FoundSearchMode.Replace);
        Assert.True(controller.CanConfirmXml); Assert.Equal(1, Assert.Single(controller.Items).DocumentId);
        await controller.ConfirmXmlSearchAsync();
        Assert.Equal(2, Assert.Single(controller.Items).DocumentId);
    }
}
