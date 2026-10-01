using System.Xml.Linq;
using DocView.Infrastructure;

namespace DocView.Tests;

/// <summary>Legacy compatibility repairs preserve criterion meaning and never guess or erase unresolved input.</summary>
public sealed class LegacySearchXmlTests
{
    private readonly LegacySearchXmlAdapter adapter = new();

    [Theory]
    [InlineData("Send", "9", false)]
    [InlineData("Email", "1", false)]
    [InlineData("Download", "2", false)]
    [InlineData("Print", "4", false)]
    [InlineData("Fax", "8", false)]
    [InlineData("NotEmail", "1", true)]
    [InlineData("NotDownload", "2", true)]
    [InlineData("NotPrint", "4", true)]
    [InlineData("NotFax", "8", true)]
    [InlineData("NotSend", "9", true)]
    public void KnownFamiliesMatchLegacyDefaultsAndAreIdempotent(string name, string mask, bool negative)
    {
        var input = $"<Options><Option name='Image.{name}' open='true' custom='kept'/></Options>";
        var result = adapter.Normalize(input);
        Assert.True(result.ParsedOptions); Assert.Equal(input, result.OriginalXml);
        Assert.Empty(result.Warnings); Assert.Single(result.Changes);
        var nodes = XDocument.Parse(result.Xml).Root!.Elements().ToArray();
        string prefix = negative ? "Image.NotSpreadOut" : "Image.SpreadOut";
        Assert.Equal(5, nodes.Length);
        Assert.Equal([prefix, prefix + "Who", prefix + "When", prefix + "How", prefix + "Where"],
            nodes.Select(x => (string?)x.Attribute("name")));
        Assert.Equal("true", (string?)nodes[0].Attribute("open"));
        Assert.Equal("kept", (string?)nodes[0].Attribute("custom"));
        Assert.Equal(mask, (string?)nodes[3].Attribute("value"));
        var second = adapter.Normalize(result.Xml);
        Assert.Equal(result.Xml, second.Xml); Assert.Empty(second.Changes); Assert.Empty(second.Warnings);
    }

    [Fact]
    public void AttributesValuesUnknownOptionsAndCommentsSurviveNodeBasedRepair()
    {
        const string input = """
            <Options version="old"><!--keep-->
            <Option name="Image.Email" />
            <Option name="Image.СубъектОтправкиЭлПочты" value="42" open="true" />
            <Option name="Image.ДатаОтправкиЭлПочты" value="2020-01-01" mode="after" />
            <Option name="Image.АдресЭлПочты" value="a&amp;b@example.test" />
            <Option name="Unknown" value='Image.Email &quot;Image.Print&quot;' extra="1" />
            </Options>
            """;
        var result = adapter.Normalize(input); Assert.Empty(result.Warnings);
        var root = XDocument.Parse(result.Xml).Root!;
        var nodes = root.Elements().ToDictionary(x => (string)x.Attribute("name")!);
        Assert.Equal("42", (string?)nodes["Image.SpreadOutWho"].Attribute("value"));
        Assert.Equal("after", (string?)nodes["Image.SpreadOutWhen"].Attribute("mode"));
        Assert.Equal("2020-01-01", (string?)nodes["Image.SpreadOutWhen"].Attribute("value"));
        Assert.Equal("a&b@example.test", (string?)nodes["Image.SpreadOutWhere"].Attribute("value"));
        Assert.True(XNode.DeepEquals(XDocument.Parse(input).Root!.Elements().Last(), nodes["Unknown"]));
        Assert.Equal("old", (string?)root.Attribute("version")); Assert.Single(root.Nodes().OfType<XComment>());
    }

    [Theory]
    [InlineData("", "9")]
    [InlineData("0", "9")]
    [InlineData("3", "9")]
    [InlineData("1", "8")]
    [InlineData(" 2 ", "1")]
    [InlineData(null, "9")]
    public void OldSendModeMapsWithoutLosingItsOtherAttributes(string? oldValue, string expected)
    {
        var how = new XElement("Option", new XAttribute("name", "Image.ТипОтправки"), new XAttribute("open", "true"));
        if (oldValue is not null) how.SetAttributeValue("value", oldValue);
        var input = new XElement("Options", new XElement("Option", new XAttribute("name", "Image.Send")), how).ToString();
        var result = adapter.Normalize(input); Assert.Empty(result.Warnings);
        var actual = XDocument.Parse(result.Xml).Root!.Elements().Single(x => (string?)x.Attribute("name") == "Image.SpreadOutHow");
        Assert.Equal(expected, (string?)actual.Attribute("value")); Assert.Equal("true", (string?)actual.Attribute("open"));
    }

    [Theory]
    [InlineData("Image.СубъектОтправкиНаПринтер", "Image.SpreadOutWho")]
    [InlineData("Image.ДатаНеОтправкиФакса", "Image.NotSpreadOutWhen")]
    public void AWhoOrWhenAnchorRestoresMissingFamilyWithoutLosingValue(string oldName, string newName)
    {
        var result = adapter.Normalize($"<Options><Option name='{oldName}' value='42'/></Options>");
        Assert.Single(result.Changes); Assert.Empty(result.Warnings);
        var nodes = XDocument.Parse(result.Xml).Root!.Elements().ToArray(); Assert.Equal(5, nodes.Length);
        Assert.Equal("42", (string?)nodes.Single(x => (string?)x.Attribute("name") == newName).Attribute("value"));
    }

    [Theory]
    [InlineData("<Option name='Image.Email'/><Option name='Image.Print'/>", "AmbiguousDistributionFamily")]
    [InlineData("<Option name='Image.Print'/><Option name='Image.SpreadOutHow' value='8'/>", "AmbiguousDistributionFamily")]
    [InlineData("<Option name='Image.Print'/><Option name='Image.Print'/>", "AmbiguousDistributionFamily")]
    [InlineData("<Option name='Image.ТипОтправки' value='2'/>", "IncompleteDistributionFamily")]
    [InlineData("<Option name='Image.АдресЭлПочты' value='test'/>", "IncompleteDistributionFamily")]
    [InlineData("<Option name='Image.Send'/><Option name='Image.ТипОтправки' value='broken'/>", "UnknownSendType")]
    public void AmbiguousOrIncompleteFamilyIsRetainedWithWarning(string body, string warning)
    {
        string input = "<Options>" + body + "</Options>";
        var result = adapter.Normalize(input);
        Assert.True(result.ParsedOptions); Assert.Equal(input, result.Xml); Assert.Empty(result.Changes);
        Assert.NotEmpty(result.Warnings); Assert.All(result.Warnings, x => Assert.Equal(warning, x.Code));
    }

    [Fact]
    public void IndependentNegativeFamilyCanUpgradeWhilePositiveConflictRemainsIntact()
    {
        var result = adapter.Normalize("<Options><Option name='Image.Print'/><Option name='Image.Email'/><Option name='Image.NotFax'/></Options>");
        Assert.Equal(2, result.Warnings.Count); Assert.Single(result.Changes);
        var names = XDocument.Parse(result.Xml).Root!.Elements().Select(x => (string?)x.Attribute("name")).ToArray();
        Assert.Contains("Image.Print", names); Assert.Contains("Image.Email", names); Assert.Contains("Image.NotSpreadOut", names);
    }

    [Theory]
    [InlineData("<Options><Option", "InvalidXml")]
    [InlineData("<!DOCTYPE Options [<!ENTITY x SYSTEM 'file:///not-to-be-opened'>]><Options>&x;</Options>", "InvalidXml")]
    [InlineData("<Else/>", "UnexpectedEnvelope")]
    [InlineData("<Options xmlns='unexpected'><Option name='Image.Print'/></Options>", "UnexpectedEnvelope")]
    [InlineData("<Options><Option name='Image.Print'><Option name='Image.Email'/></Option></Options>", "UnexpectedEnvelope")]
    [InlineData("<Options>truncated condition</Options>", "UnexpectedEnvelope")]
    [InlineData("<Options><Option name='Image.Print'>condition</Option></Options>", "UnexpectedEnvelope")]
    public void InvalidOrUnsupportedEnvelopeNeverBecomesAnEmptySearch(string input, string code)
    {
        var result = adapter.Normalize(input); Assert.False(result.ParsedOptions);
        Assert.Equal(input, result.Xml); Assert.Equal(input, result.OriginalXml);
        Assert.Equal(code, Assert.Single(result.Warnings).Code); Assert.Empty(result.Changes);
    }

    [Fact]
    public void ResourceBoundsReturnDiagnosticsAndPreserveSource()
    {
        string[] inputs = [new(' ', LegacySearchXmlAdapter.MaximumCharacters + 1),
            string.Concat(Enumerable.Repeat("<n>", 34)) + string.Concat(Enumerable.Repeat("</n>", 34)),
            "<Options>" + string.Concat(Enumerable.Repeat("<Option/>", 2049)) + "</Options>"];
        string[] codes = ["InputLimit", "DepthLimit", "OptionLimit"];
        for (int i = 0; i < inputs.Length; i++)
        {
            var result = adapter.Normalize(inputs[i]); Assert.False(result.ParsedOptions);
            Assert.Equal(inputs[i], result.Xml); Assert.Equal(codes[i], Assert.Single(result.Warnings).Code);
        }
    }

    [Fact]
    public void UnknownAndCurrentCriteriaStayByteForByteUnchangedWithoutClaimingSemanticValidation()
    {
        const string input = "<Options> <Option name='Unknown' value='bad'/> <Option name='КодДокумента' value='oops'/></Options>";
        var result = adapter.Normalize(input); Assert.True(result.ParsedOptions);
        Assert.Equal(input, result.Xml); Assert.Empty(result.Changes);
        // ParsedOptions describes only the envelope; a future criterion validator must diagnose both values.
    }
}
