using DocView.Browser.Contracts;
using DocView.Infrastructure;

namespace DocView.Tests;

/// <summary>Protects electronic-only opt-in routing without launching a browser, GUI, SQL or shared archive.</summary>
public sealed class LegacyBrowserConfigurationTests
{
    [Fact]
    public void Empty_mapping_uses_legacy_compatible_domain_stand_engine()
    {
        var policy = BrowserCompatibilityConfiguration.Parse(null, Origins("https://forms.example"));
        Assert.Equal(ElectronicFormBrowserEngine.Legacy, policy.EngineFor(new("https://forms.example/editor?docid=1")));
    }

    [Fact]
    public void Explicit_mapping_uses_exact_origin_and_preserves_other_Chromium_forms()
    {
        var policy = BrowserCompatibilityConfiguration.Parse("https://forms.example=Legacy;https://modern.example=Chromium", Origins("https://forms.example", "https://modern.example"));
        Assert.Equal(ElectronicFormBrowserEngine.Legacy, policy.EngineFor(new("https://forms.example/editor")));
        Assert.Equal(ElectronicFormBrowserEngine.Chromium, policy.EngineFor(new("https://modern.example/editor")));
    }

    [Theory]
    [InlineData("http://forms.example/editor")]
    [InlineData("https://forms.example:444/editor")]
    [InlineData("https://sub.forms.example/editor")]
    [InlineData("https://forms.example.attacker.invalid/editor")]
    [InlineData("https://user@forms.example/editor")]
    [InlineData("file:///C:/synthetic.html")]
    public void Origin_mapping_does_not_authorize_other_scheme_port_host_or_local_file(string address)
    {
        var policy = BrowserCompatibilityConfiguration.Parse("https://forms.example=Legacy", Origins("https://forms.example"));
        Assert.Throws<BrowserProcessException>(() => policy.EngineFor(new(address)));
    }

    [Fact]
    public void Mapping_outside_allowed_origins_cannot_expand_access()
    {
        var policy = BrowserCompatibilityConfiguration.Parse("https://outside.example=Legacy", Origins("https://forms.example"));
        Assert.Throws<BrowserProcessException>(() => policy.EngineFor(new("https://outside.example/form")));
        Assert.Equal(ElectronicFormBrowserEngine.Legacy, policy.EngineFor(new("https://forms.example/form")));
    }

    [Fact]
    public void Policy_captures_allowed_origins_instead_of_borrowing_mutable_authority()
    {
        var allowed = Origins("https://forms.example");
        var policy = BrowserCompatibilityConfiguration.Parse("https://forms.example=Legacy", allowed);
        allowed.Clear(); allowed.Add("https://outside.example");
        Assert.Equal(ElectronicFormBrowserEngine.Legacy, policy.EngineFor(new("https://forms.example/form")));
        Assert.Throws<BrowserProcessException>(() => policy.EngineFor(new("https://outside.example/form")));
    }

    [Theory]
    [InlineData("https://forms.example=legacy")]
    [InlineData("https://forms.example=WebView2")]
    [InlineData("https://*.example=Legacy")]
    [InlineData("https://forms.example/path=Legacy")]
    [InlineData("https://forms.example?x=1=Legacy")]
    [InlineData("https://forms.example=Legacy;https://forms.example=Chromium")]
    [InlineData("https://forms.example")]
    public void Invalid_unknown_wildcard_and_duplicate_configuration_fails_explicitly(string mapping) =>
        Assert.Throws<InvalidOperationException>(() => BrowserCompatibilityConfiguration.Parse(mapping, Origins("https://forms.example")));

    [Fact]
    public void Excessive_configuration_is_rejected_before_parsing() =>
        Assert.Throws<InvalidOperationException>(() => BrowserCompatibilityConfiguration.Parse(new string('x', 8193), Origins("https://forms.example")));

    [Fact]
    public void Missing_installed_Legacy_host_fails_instead_of_returning_Chromium()
    {
        string installation = Path.Combine(Path.GetTempPath(), "docview-ie-policy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(installation, "BrowserHost"));
        try
        {
            string chromium = Path.Combine(installation, "BrowserHost", "DocView.Browser.Host.exe");
            var policy = BrowserCompatibilityConfiguration.Parse("https://forms.example=Legacy", Origins("https://forms.example"));
            Assert.Throws<BrowserProcessException>(() => policy.SelectExecutable(new("https://forms.example/form"), chromium));
            string legacy = Path.Combine(installation, "LegacyBrowserHost", "DocView.Browser.LegacyHost.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllBytes(legacy, []);
            Assert.Equal(legacy, policy.SelectExecutable(new("https://forms.example/form"), chromium));
        }
        finally { Directory.Delete(installation, recursive: true); }
    }

    [Fact]
    public void Explicit_Chromium_navigation_retains_trusted_Chromium_path_without_touching_Legacy()
    {
        var policy = BrowserCompatibilityConfiguration.Parse("https://forms.example=Chromium", Origins("https://forms.example"));
        string chromium = Path.GetFullPath(Path.Combine("installation", "BrowserHost", "DocView.Browser.Host.exe"));
        Assert.Equal(chromium, policy.SelectExecutable(new("https://forms.example/form"), chromium));
    }

    [Fact]
    public void Portable_infrastructure_does_not_reference_MSHTML_or_WindowsForms() =>
        Assert.DoesNotContain(typeof(BrowserCompatibilityConfiguration).Assembly.GetReferencedAssemblies(),
            reference => reference.Name is "System.Windows.Forms" or "Microsoft.mshtml");

    private static HashSet<string> Origins(params string[] values) => new(values, StringComparer.Ordinal);
}
