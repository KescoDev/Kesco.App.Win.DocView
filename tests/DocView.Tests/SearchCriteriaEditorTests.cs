using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Independent editor invariants and compatibility checks for every migrated user-facing criterion family.</summary>
public sealed class SearchCriteriaEditorTests
{
    internal static readonly DateTime Today = new(2026, 10, 1);
    internal static readonly SearchXmlAnalyzer Analyzer = new(new LegacySearchXmlAdapter());
    private static SearchCriteriaXmlEditor Editor() => new(new LegacySearchXmlAdapter());
    public static IEnumerable<object[]> CatalogCases() => SearchCriterionCatalog.All.Select(x => new object[] { x.Name });
    /// <summary>Builds valid independent sample inputs; group dependencies are explicit, never inferred from parser output.</summary>
    internal static string Sample(string name)
    {
        var descriptor = SearchCriterionCatalog.Find(name)!;
        var attributes = descriptor.Fields.ToDictionary(x => x.Attribute, x => x.Default);
        foreach (var field in descriptor.Fields)
        {
            if (field.Flag) continue;
            if (field.Attribute is "min" or "max") attributes[field.Attribute] = field.Caption.Contains("дд.ММ") ? "01.10.2026" : "1";
            else if (field.Attribute is "value" or "value2" or "ID" && attributes[field.Attribute].Length == 0) attributes[field.Attribute] = "1";
        }
        if (name == "СтрокаПоиска") attributes["value"] = "DV-TEST";
        var edited = Editor().Apply("<Options/>", null, name, attributes);
        if (name.StartsWith("Image.SpreadOut", StringComparison.Ordinal) && name != "Image.SpreadOutHow")
            return Editor().Apply(edited.Xml, null, "Image.SpreadOutHow", new Dictionary<string, string> { ["value"] = "15" }).Xml;
        if (name.StartsWith("Image.NotSpreadOut", StringComparison.Ordinal) && name != "Image.NotSpreadOutHow")
            return Editor().Apply(edited.Xml, null, "Image.NotSpreadOutHow", new Dictionary<string, string> { ["value"] = "15" }).Xml;
        return edited.Xml;
    }
    [Theory, MemberData(nameof(CatalogCases))]
    public void EverySelectableConditionProducesAnExecutableReviewedCriterion(string name)
    {
        var analysis = Analyzer.Analyze(Sample(name), Today);
        Assert.True(analysis.CanExecute); Assert.NotEmpty(analysis.Criteria);
        Assert.All(analysis.Review, review => Assert.Null(review.Problem));
    }
    [Fact]
    public void ReadingDoesNotRepairAndEditingPreservesUnknownMetadataAndFixedRestrictions()
    {
        const string raw = "<Options marker='source'><!--keep--><Option name='находится в Работе' value='42' fixed='TRUE'/><Option name='Название' value='MÖ [%] _~' future='x'/><Option name='future' value='original'/></Options>";
        var editor = Editor(); Assert.Equal(raw, editor.Read(raw).Xml);
        var edited = editor.Apply(raw, 1, "Название", new Dictionary<string, string> { ["value"] = "A & B <x>" });
        var tree = XDocument.Parse(edited.Xml);
        Assert.Equal("source", (string?)tree.Root!.Attribute("marker")); Assert.Contains("<!--keep-->", edited.Xml);
        Assert.Equal("x", edited.Options[1].Attributes["future"]); Assert.Equal("A & B <x>", edited.Options[1].Attributes["value"]);
        Assert.Equal("находится в Работе", edited.Options[0].Name); Assert.Equal("42", edited.Options[0].Attributes["value"]);
        Assert.Equal("original", edited.Options[2].Attributes["value"]);
        Assert.Throws<ArgumentException>(() => editor.Remove(edited.Xml, 0));
        Assert.Throws<ArgumentException>(() => editor.Apply(edited.Xml, 0, "находится в Работе", new Dictionary<string, string>()));
        Assert.Single(editor.Clear(edited.Xml).Options); Assert.True(editor.Clear(edited.Xml).Options[0].Fixed);
        Assert.Equal(2, editor.Remove(edited.Xml, 2).Options.Count);
    }
    [Theory]
    [InlineData("<!DOCTYPE Options [<!ENTITY x SYSTEM 'file:///outside'>]><Options/>")]
    [InlineData("<Options><Option><Option/></Option></Options>")]
    [InlineData("<Other/>")]
    [InlineData("<Options>body</Options>")]
    public void UnsafeOrUnexpectedXmlCannotReplaceAnEditorSnapshot(string xml) => Assert.Throws<ArgumentException>(() => Editor().Read(xml));
    [Fact]
    public void CapacityAndProtectedAttributesCannotBypassFixedRestrictions()
    {
        var editor = Editor(); var attributes = new Dictionary<string, string> { ["value"] = "1" };
        string full = "<Options>" + string.Concat(Enumerable.Repeat("<Option name='future'/>", 128)) + "</Options>";
        Assert.Throws<ArgumentException>(() => editor.Apply(full, null, "КодДокумента", attributes));
        Assert.Throws<ArgumentException>(() => editor.Read(new string('x', 262145)));
        Assert.Throws<ArgumentException>(() => editor.Apply("<Options/>", null, "КодДокумента", new Dictionary<string, string> { ["fixed"] = "true" }));
    }
    [Theory]
    [InlineData(null, DocumentTextPosition.PrefixOrSuffix)]
    [InlineData("contains", DocumentTextPosition.Contains)]
    [InlineData("prefix", DocumentTextPosition.Prefix)]
    [InlineData("edges", DocumentTextPosition.PrefixOrSuffix)]
    public void NumberPositionsPreserveOldXmlAndExplicitNewModes(string? position, DocumentTextPosition expected)
    {
        var option = new XElement("Option", new XAttribute("name", "Номер"), new XAttribute("value", "AB%_[~]"), new XAttribute("mode", "intext"));
        if (position is not null) option.SetAttributeValue("position", position);
        var result = Analyzer.Analyze(new XElement("Options", option).ToString(), Today);
        var text = Assert.IsType<DocumentTextCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(expected, text.Position); Assert.Equal("AB%_[~]", text.Value);
    }
    [Fact]
    public async Task QueuedEditorInvalidatesConfirmationsAndCannotUsePositionsAfterRawEdits()
    {
        var store = new SimulatedFoundSearchStore([new(1, "one", "type", "", null)]);
        await using var controller = new FoundSearchController(new(store, NullLogger<FoundSearchService>.Instance), Analyzer, criteriaEditor: Editor());
        await controller.LoadCriteriaAsync("<Options><Option name='Название' value='one'/><Option name='future'/></Options>");
        await controller.SearchXmlAsync(controller.CriteriaDocument!.Xml, FoundSearchMode.Replace); Assert.True(controller.CanConfirmXml);
        await controller.ApplyCriterionAsync(0, "Название", new Dictionary<string, string> { ["value"] = "two" });
        Assert.False(controller.CanConfirmXml); Assert.Equal("two", controller.CriteriaDocument!.Options[0].Attributes["value"]);
        controller.InvalidateCriteriaEditor(); Assert.Null(controller.CriteriaDocument);
        await controller.RemoveCriterionAsync(0); Assert.Null(controller.CriteriaDocument);
        await controller.LoadCriteriaAsync("<Options><Option name='Название' value='one' fixed='true'/><Option name='future'/></Options>");
        await controller.ClearCriteriaAsync(); Assert.Single(controller.CriteriaDocument!.Options); Assert.True(controller.CriteriaDocument.Options[0].Fixed);
    }
    [Fact]
    public async Task NegativeOnlyDistributionRetainsLegacyExplicitBroadSearchWarning()
    {
        var store = new SimulatedFoundSearchStore([new(1, "one", "type", "", null)]);
        await using var controller = new FoundSearchController(new(store, NullLogger<FoundSearchService>.Instance), Analyzer);
        await controller.SearchXmlAsync(Sample("Image.NotSpreadOutHow"), FoundSearchMode.Replace);
        Assert.True(controller.CanConfirmXml); Assert.True(controller.IsBroadXmlConfirmation); Assert.Null(controller.Receipt);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(1, controller.Receipt!.Count);
    }
}
