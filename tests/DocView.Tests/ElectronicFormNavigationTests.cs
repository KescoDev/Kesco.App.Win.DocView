using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Infrastructure;

namespace DocView.Tests;

/// <summary>Guards form navigation before any native browser is started, including exact origin and legacy query semantics.</summary>
public sealed class ElectronicFormNavigationTests
{
    private static readonly HashSet<string> Origins = ["https://forms.example.test", "http://127.0.0.1:18080"];

    [Theory]
    [InlineData("file:///C:/private.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://name:secret@forms.example.test/form")]
    [InlineData("/relative")]
    public void UnsafeTemplateIsRejectedBeforeBrowserLaunch(string template)
    {
        var request = Navigation(template);
        Assert.Throws<DocumentContentException>(() => new ElectronicFormNavigationPolicy().Resolve(request));
    }
    [Theory]
    [InlineData("https://forms.example.test.evil.test/form")]
    [InlineData("https://forms.example.test:8443/form")]
    public void ConfiguredWebTemplateUsesTheExistingOptionalStandOriginRestriction(string template)
    {
        // Navigation origins have been opt-in since before B59. Scheme/credentials remain unconditional refusals above.
        var policy = new ElectronicFormNavigationPolicy();
        if (BrowserOrigins.EnforceNavigationOrigins)
            Assert.Throws<DocumentContentException>(() => policy.Resolve(Navigation(template)));
        else Assert.Equal(new Uri(template).GetLeftPart(UriPartial.Authority),policy.Resolve(Navigation(template)).GetLeftPart(UriPartial.Authority));
    }

    [Fact]
    public void ResolvingTemplatePreservesLegacyCaseSensitiveReplacementAndOriginalValues()
    {
        var subscription = Guid.NewGuid();
        var result = new ElectronicFormNavigationPolicy().Resolve(Navigation(
            "https://forms.example.test/form?ID=2&id=3&docview=old&DOCVIEW=other&note=A%2BB+text&NoSign=0")
            with
        { Subscription = subscription, ShowWebPanel = false });
        Assert.Equal("?ID=2&id=42&docview=" + subscription.ToString("D") + "3&docview=old&DOCVIEW=other&note=A%2BB+text&NoSign=0&NoSign=1", result.Query);
        Assert.Equal("/form", result.AbsolutePath);
    }

    [Fact]
    public void LiteralPercentIsCanonicalizedOnceWithoutChangingItsValue()
    {
        var result = new ElectronicFormNavigationPolicy().Resolve(Navigation("https://forms.example.test/form?note=%ZZ"));
        Assert.Equal("?note=%25ZZ&id=42&docview=1", result.Query);
    }

    [Theory]
    [InlineData(true, true, true, "1", false)]
    [InlineData(false, true, true, "1", false)]
    [InlineData(true, false, true, "1", true)]
    [InlineData(true, true, false, "1", true)]
    public void ExplicitFallbackUsesWindowAndImageSignPolicy(bool main, bool panel, bool images, string docview, bool noSign)
    {
        var request = Navigation("") with
        {
            IsMainWindow = main,
            ShowWebPanel = panel,
            Metadata = new(42, 1, true, images, ""),
            SettingsFallback = new("http://127.0.0.1:18080/form")
        };
        var result = new ElectronicFormNavigationPolicy().Resolve(request);
        Assert.Equal("?id=42&docview=" + docview + (noSign ? "&NoSign=1" : ""), result.Query);
    }

    [Theory]
    [InlineData("https://forms.example.test", true)]
    [InlineData("http://127.0.0.1:18080", true)]
    [InlineData("https://forms.example.test/", false)]
    [InlineData("https://forms.example.test/path", false)]
    [InlineData("https://*.example.test", false)]
    [InlineData("https://user@forms.example.test", false)]
    [InlineData("https://forms.example.test?q=1", false)]
    public void OriginConfigurationRequiresCanonicalExactIdentity(string origin, bool allowed)
        => Assert.Equal(allowed, BrowserOrigins.IsOrigin(origin));

    private static ElectronicFormNavigation Navigation(string template)
        => new(new(42, 1, true, true, template), Guid.Empty, true, true, null, Origins);
}
