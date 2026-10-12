using DocView.Application;

namespace DocView.Tests;

public sealed class EmployeeProfileNavigationTests
{
    [Theory]
    [InlineData("https://fixture.invalid/users/", "https://fixture.invalid/users/42")]
    [InlineData("https://fixture.invalid/card.aspx?id=", "https://fixture.invalid/card.aspx?id=42")]
    public async Task UsesLegacyKey60AndExactIdConcatenation(string prefix, string expected)
    {
        var reader = new Reader(new(prefix));
        Assert.Equal(expected, (await new EmployeeProfileNavigation(reader).ResolveAsync(42, default)).AbsoluteUri);
        Assert.Equal(WebFormAddressKind.EmployeeProfile, reader.Kind); Assert.Equal(60, (int)reader.Kind);
    }
    [Fact]
    public async Task MissingUrlAndCancellationNeverInventNavigation()
    {
        await Assert.ThrowsAsync<DocumentContentException>(() => new EmployeeProfileNavigation(new Reader(null)).ResolveAsync(42, default));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new EmployeeProfileNavigation(new Reader(new("https://fixture.invalid/"))).ResolveAsync(42, cancellation.Token));
    }
    private sealed class Reader(Uri? value) : IWebFormAddressReader
    {
        internal WebFormAddressKind Kind;
        public Task<Uri?> ReadAsync(WebFormAddressKind kind, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Kind = kind; return Task.FromResult(value); }
    }
}
