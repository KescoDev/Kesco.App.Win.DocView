using DocView.Browser.Contracts;

namespace DocView.Tests;

public sealed class Ui59WebLinkTests
{
    [Theory]
    [InlineData("../help", true, "https://example.test/help")]
    [InlineData("https://other.test/help", true, "https://other.test/help")]
    [InlineData("#inside", false, "")]
    [InlineData("javascript:window.save()", false, "")]
    [InlineData("file:///C:/Windows/test.exe", false, "")]
    [InlineData("https://user:password@example.test/path", false, "")]
    [InlineData("https://example.test/path\nargument", false, "")]
    public void OnlyOrdinaryWebLinksResolve(string target, bool expected, string address)
    {
        Assert.Equal(expected, BrowserWebLinks59.TryResolve(target,"https://example.test/form/index",out var uri));
        if (expected) Assert.Equal(address,uri.AbsoluteUri);
    }
    [Fact]
    public void LinkNoticeCannotMasqueradeAsCommandAcknowledgementOrSelection()
    {
        var notice = new BrowserNotice(BrowserProtocol.Version,Guid.Empty,BrowserState.Ready, ExternalLink:new(Guid.NewGuid(),"https://example.test/help"));
        notice.Validate();
        Assert.Throws<InvalidDataException>(() => (notice with { CommandId=Guid.NewGuid() }).Validate());
        Assert.Throws<InvalidDataException>(() => (notice with { State=BrowserState.Loaded }).Validate());
    }
}
