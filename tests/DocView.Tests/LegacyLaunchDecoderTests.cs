using System.Xml.Linq;
using DocView.Application;
using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class LegacyLaunchDecoderTests
{
    [Theory]
    [InlineData("id=42 i=121 p=3")]
    [InlineData("DOCVIEW:ID=42&i=121&p=3")]
    [InlineData("docview:id%3D42%26i%3D121%26p%3D3")]
    [InlineData("<opendoc id='42' imageid='121' page='3'/>")]
    public void SourceTextUriAndXmlPreserveCapturedDocumentImageAndOneBasedPage(string command)
    {
        var request = LegacyLaunchDecoder.Decode(command);
        Assert.Equal(new OpenDocumentLaunch(42, 121, 3), Assert.IsType<OpenDocumentLaunch>(Assert.Single(request.Commands)));
    }

    [Theory]
    [InlineData("<opendoc id='42'/>", 42, null)]
    [InlineData("<opendoc imageid='121'/>", null, 121)]
    [InlineData("<opendoc id='42' imageid='0' page='0'/>", 42, -2)]
    [InlineData("id=42 i=-9 p=0", 42, -2)]
    public void SourceOmittedDefaultAndImageOnlyIdentitiesStayDistinct(string command, int? document, int? image)
    {
        var decoded = Assert.IsType<OpenDocumentLaunch>(Assert.Single(LegacyLaunchDecoder.Decode(command).Commands));
        Assert.Equal(document, decoded.DocumentId); Assert.Equal(image, decoded.ImageId); Assert.Equal(1, decoded.Page);
    }

    [Fact]
    public void FilePrefixAndMultipleXmlCommandsDecodeWithoutProbingFilesOrDirectories()
    {
        var request = LegacyLaunchDecoder.Decode("\"C:\\no-existing-synthetic\\file.tif\" <path open='|\\L:3\\T:4'/> <opendoc id='42' newwindow='0' replicate='true'/>");
        Assert.Equal(3, request.Commands.Length); Assert.IsType<OpenFileLaunch>(request.Commands[0]);
        Assert.Equal("|\\L:3\\T:4", Assert.IsType<OpenCatalogLaunch>(request.Commands[1]).Path);
        var document = Assert.IsType<OpenDocumentLaunch>(request.Commands[2]); Assert.False(document.NewWindow); Assert.True(document.Replicate);
    }

    [Fact]
    public void AllActiveXmlCommandsHaveClosedTypesAndNoDispatchOrNetworkSideEffect()
    {
        var request = LegacyLaunchDecoder.Decode("""
            <tray/><test/><exit/><console stop='1'/><printdocs ids='42,43'/>
            <senddocs ids='42' filesize='100' email='private@example.invalid'/>
            <sendmessage id='42' message='private payload' empids='7,8' opendoc='1' checkall='1'/>
            <checksimilar type='4' id='0' number='private number' date='09.10.2026' wndHandle='101'/>
            <search search='private term'/><opendoc cmd='print' ids='42,43'/>
            """);
        Assert.Collection(request.Commands,
            command => Assert.IsType<TrayLaunch>(command), command => Assert.IsType<ActivateLaunch>(command), command => Assert.IsType<ExitLaunch>(command),
            command => Assert.False(Assert.IsType<ConsoleLaunch>(command).Enabled), command => Assert.IsType<PrintDocumentsLaunch>(command),
            command => Assert.IsType<LegacySendDocsLaunch>(command), command => Assert.IsType<ComposeMessageLaunch>(command),
            command => Assert.IsType<CheckSimilarLaunch>(command), command => Assert.IsType<SearchLaunch>(command), command => Assert.IsType<PrintDocumentsLaunch>(command));
        Assert.DoesNotContain("private", request.ToString()); foreach (var command in request.Commands) Assert.DoesNotContain("private", command.ToString());
    }

    [Fact]
    public void SourceSearchOptionsFixedTypeFlagsPersonAndDateSemanticsArePreservedForExistingEditor()
    {
        var command = Assert.IsType<SearchLaunch>(Assert.Single(LegacyLaunchDecoder.Decode("<search types='42sc' _persons='7,8a' date='20261009M' search='literal_%' title='synthetic'/>").Commands));
        var options = XElement.Parse(command.CriteriaXml);
        Assert.Equal("Options", options.Name); Assert.Equal("synthetic", (string?)options.Attribute("title"));
        XElement Option(string name) => options.Elements("Option").Single(option => (string?)option.Attribute("name") == name);
        Assert.Equal("42SC", (string?)Option("ТипДокумента").Attribute("value")); Assert.Equal("true", (string?)Option("ТипДокумента").Attribute("fixed"));
        Assert.Equal("and", (string?)Option("ЛицаКонтрагенты").Attribute("mode")); Assert.Equal("false", (string?)Option("ЛицаКонтрагенты").Attribute("fixed"));
        Assert.Equal("09.10.2026", (string?)Option("Дата").Attribute("min")); Assert.Null(Option("Дата").Attribute("max"));
        Assert.Equal("literal_%", (string?)Option("СтрокаПоиска").Attribute("value"));
    }

    [Theory]
    [InlineData("<!DOCTYPE opendoc [<!ENTITY secret SYSTEM 'file:///C:/private.txt'>]><opendoc id='42'>&secret;</opendoc>")]
    [InlineData("<opendoc id='not-an-id'/>")]
    [InlineData("id=42 id=43")]
    [InlineData("<opendoc id='42' password='private'/>")]
    [InlineData("<opendoc id='42' page='-1'/>")]
    [InlineData("<opendoc imageid='-2'/>")]
    [InlineData("<unknown name='private'/>")]
    [InlineData("<search options='&lt;!DOCTYPE Options&gt;&lt;Options/&gt;'/>")]
    [InlineData("<search options='broken'/>")]
    [InlineData("<search date='20269999'/>")]
    [InlineData("<path open='|L3|T4|'/>")]
    public void MalformedUnsupportedOrDtdInputRefusesWithOnlyASafeIssueCode(string sentence)
    {
        var error = Assert.Throws<LegacyLaunchException>(() => LegacyLaunchDecoder.Decode(sentence));
        Assert.StartsWith("Launch", error.IssueCode); Assert.DoesNotContain("private", error.Message);
    }

    [Fact]
    public void CommandPayloadAndDepthLimitsRefuseWithoutPartialDecoderOutput()
    {
        Assert.Throws<LegacyLaunchException>(() => LegacyLaunchDecoder.Decode(new string('x', 32769)));
        Assert.Throws<LegacyLaunchException>(() => LegacyLaunchDecoder.Decode(string.Concat(Enumerable.Repeat("<test/>", 33))));
        Assert.Throws<LegacyLaunchException>(() => LegacyLaunchDecoder.Decode("<search>" + string.Concat(Enumerable.Repeat("<nest>", 33)) + string.Concat(Enumerable.Repeat("</nest>", 33)) + "</search>"));
    }

    [Fact]
    public void StartupRetainsExistingOptionsAndUdcPathWhileExposingTypedLaunchRequest()
    {
        var startup = StartupCommandLine.Parse(["--full-page-cache=false", "<opendoc id='42'/>"]);
        Assert.False(startup.FullPageCacheEnabled); Assert.IsType<OpenDocumentLaunch>(Assert.Single(startup.LaunchRequest!.Commands));
        var path = "C:\\synthetic\\capture.tif"; var callback = StartupCommandLine.Parse([path]);
        Assert.Equal(new[] { path }, callback.RemainingArguments); Assert.IsType<OpenFileLaunch>(Assert.Single(callback.LaunchRequest!.Commands));
    }
}
