using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Document-scoped DB URL authorization never authorizes unrelated entry points.</summary>
public sealed class Incident48ElectronicFormTests
{
    [Theory]
    [InlineData(true, true, "1", false)]
    [InlineData(false, true, "2", false)]
    [InlineData(true, false, "1", true)]
    public async Task AuthorizedDocumentTemplateDoesNotRequireEnvironmentOrigins(bool main, bool images, string view, bool noSign)
    {
        var reader = new Reader(new(42, 7, true, images, "https://document.example.test/form?ID=old&docview=old"));
        var service = new ElectronicFormNavigationService(reader, new ElectronicFormNavigationPolicy(), NullLogger.Instance);
        var uri = await service.ResolveAsync(DocumentPropertyServiceTests.Scope, 42, Guid.Empty, main, true, null, new HashSet<string>(), default);
        Assert.Equal("?id=42&docview=" + view + (noSign ? "&NoSign=1" : ""), uri.Query);
        Assert.Equal(1, reader.Calls);
        Assert.Throws<DocumentContentException>(() => new ElectronicFormNavigationPolicy().Resolve(
            new(reader.Metadata!, Guid.Empty, true, true, null, new HashSet<string>())));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/relative")]
    [InlineData("file:///C:/private.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:password@document.example.test/form")]
    [InlineData("https://document.example.test/form#fragment")]
    public async Task AuthorizedReadStillRejectsUnsafeOrMissingTemplate(string template)
    {
        var service = new ElectronicFormNavigationService(new Reader(new(42, 7, true, true, template)), new ElectronicFormNavigationPolicy(), NullLogger.Instance);
        await Assert.ThrowsAsync<DocumentContentException>(() => service.ResolveAsync(DocumentPropertyServiceTests.Scope, 42,
            Guid.Empty, true, true, null, new HashSet<string>(), default));
    }

    [Fact]
    public void DatabaseGrantDoesNotAuthorizeUnconfiguredFallback()
    {
        var navigation = new ElectronicFormNavigation(new(42, 7, true, true, ""), Guid.Empty, true, true,
            new Uri("https://unconfigured.example.test/form"), new HashSet<string>()) { AuthorizeDocumentTypeOrigin = true };
        Assert.Throws<DocumentContentException>(() => new ElectronicFormNavigationPolicy().Resolve(navigation));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokedOrMissingElectronicDataCannotGrantOrigin(bool revoked)
    {
        var reader = new Reader(revoked ? null : new(42, 7, false, true, "https://document.example.test/form"));
        var service = new ElectronicFormNavigationService(reader, new ElectronicFormNavigationPolicy(), NullLogger.Instance);
        await Assert.ThrowsAsync<DocumentContentException>(() => service.ResolveAsync(DocumentPropertyServiceTests.Scope, 42,
            Guid.Empty, true, true, null, new HashSet<string>(), default));
    }

    [Fact]
    public void DocumentRouteRetainsLegacyEngineAndSeparateSelectorBoundary()
    {
        var address = new Uri("https://document.example.test/form");
        var routing = BrowserCompatibilityConfiguration.Parse(null, new HashSet<string>());
        Assert.Equal(ElectronicFormBrowserEngine.Legacy, routing.EngineForDocument(address));
        Assert.Throws<BrowserProcessException>(() => routing.EngineFor(address));
        var explicitMapping = BrowserCompatibilityConfiguration.Parse("https://document.example.test=Chromium", new HashSet<string>());
        Assert.Equal(ElectronicFormBrowserEngine.Chromium, explicitMapping.EngineForDocument(address));
        Assert.Throws<BrowserProcessException>(() => explicitMapping.EngineFor(address));
    }

    private sealed class Reader(ElectronicFormMetadata? metadata) : IElectronicFormReader
    {
        internal ElectronicFormMetadata? Metadata = metadata;
        internal int Calls;
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; return Task.FromResult(Metadata); }
    }
}
