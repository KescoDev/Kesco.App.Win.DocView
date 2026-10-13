using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ElectronicFormUrl57Tests
{
    [Theory]
    [InlineData("/form")]
    [InlineData("/form?id=")]
    [InlineData("/form?ID=old&docview=old&NoSign=0")]
    [InlineData("/form?docid=42&id=7&note=A%2BB+text&x=%D0%90")]
    [InlineData("/form#section")]
    [InlineData("/form?empty=&flag&two=2&two=3")]
    public void PolicyMatchesPinnedLegacyStringConstructionIncludingOrderingAndDuplicates(string path)
    {
        var subscription = Guid.Parse("7584a047-dd22-4c4a-9a33-1d25f5117690");
        foreach (var guid in new[] { Guid.Empty, subscription }) foreach (bool main in new[] { false, true })
        foreach (bool panel in new[] { false, true }) foreach (bool images in new[] { false, true })
        {
            string template = "https://forms.example.test" + path;
            string expected = Legacy(template, 42, guid, panel, images);
            var actual = new ElectronicFormNavigationPolicy().Resolve(new(new(42, 1, true, images, template), guid, main, panel, null,
                new HashSet<string> { "https://forms.example.test" }));
            Assert.Equal(new Uri(expected).AbsoluteUri, actual.AbsoluteUri);
        }
    }
    [Fact]
    public async Task ElectronicSelectionUsesViewSubscriptionAndPanelShownWithoutUnconditionalNoSign()
    {
        var content = new DocumentViewerContentTests.Fixture();
        await using var preview = new PreviewViewModel(content.Catalog);
        var policy = new CapturePolicy(); var display = new Display();
        await using var model = new ElectronicFormViewModel(preview, new(new Forms(), policy, NullLogger.Instance), display,
            f => f(), new HashSet<string> { "https://forms.example.test" }, null, false, NullLogger.Instance);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var subscription = preview.ElectronicFormSubscription; Assert.NotEqual(Guid.Empty, subscription);
        await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1));
        await display.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(subscription, policy.Last!.Subscription); Assert.True(policy.Last.ShowWebPanel);
        Assert.DoesNotContain("NoSign", display.Address!.Query);
        Assert.Contains(subscription.ToString("D"), display.Address.Query);
        preview.Clear(); Assert.Equal(Guid.Empty, preview.ElectronicFormSubscription);
    }
    internal static string Legacy(string url, int id, Guid subscription, bool panel, bool images)
    {
        string identity = "id=" + id + "&docview=" + (subscription != Guid.Empty ? subscription.ToString() : "1");
        url = url.IndexOf("id=", StringComparison.Ordinal) > 0 ? url.Replace("id=", identity, StringComparison.Ordinal) :
            url + (url.IndexOf('?') > 0 ? "&" : "?") + identity;
        if (!panel || !images) url += "&NoSign=1";
        return url;
    }
    private sealed class Forms : IElectronicFormReader
    {
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
            => Task.FromResult<ElectronicFormMetadata?>(new(1, 1, true, true, "https://forms.example.test/form?id="));
    }
    private sealed class CapturePolicy : IElectronicFormNavigationPolicy
    {
        internal ElectronicFormNavigation? Last;
        public Uri Resolve(ElectronicFormNavigation navigation) { Last = navigation; return new ElectronicFormNavigationPolicy().Resolve(navigation); }
    }
    private sealed class Display : IElectronicFormDisplay
    {
        public event Action<ElectronicFormDisplayState>? StateChanged;
        internal Uri? Address;
        internal readonly TaskCompletionSource Loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task ShowAsync(Uri address, CancellationToken token) { Address = address; StateChanged?.Invoke(ElectronicFormDisplayState.Loaded); Loaded.TrySetResult(); return Task.CompletedTask; }
        public Task ClearAsync(CancellationToken token) => Task.CompletedTask;
    }
}
