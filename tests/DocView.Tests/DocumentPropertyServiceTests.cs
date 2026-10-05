using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>B11 fresh authorization/facts, full-baseline conflicts, conditional receipts and observed cancellation without write retry.</summary>
public sealed class DocumentPropertyServiceTests
{
    internal static readonly DocumentReadContext Scope = new DocumentNodeContext(1);
    internal sealed class Store : IDocumentPropertyStore
    {
        internal DocumentPropertySnapshot? Current = Snapshot();
        internal DocumentPropertyFacts? CurrentFacts = Facts();
        internal int Saves;
        internal bool Denied, ThrowOnWrite, MissingReceipt;
        internal DocumentPropertyConfirmedSteps PartialFailure;
        internal Func<CancellationToken, Task>? BeforeRead;
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token)
        { if (BeforeRead is not null) await BeforeRead(token); token.ThrowIfCancellationRequested(); return Denied ? null : Current; }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(CurrentFacts); }
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Saves++; if (ThrowOnWrite) throw new IOException("Test transport receipt lost");
            if (PartialFailure != DocumentPropertyConfirmedSteps.None)
            {
                Current = Current! with { Values = review.Validation.Candidate };
                throw new DocumentPropertyException("PartialFixture", true, PartialFailure);
            }
            return Task.FromResult(new DocumentPropertyWrite(DocumentPropertyWriteOutcome.Saved, MissingReceipt ? null : Current! with { Values = review.Validation.Candidate }));
        }
    }
    internal sealed class Clock : TimeProvider
    { public override DateTimeOffset GetUtcNow() => new(2026, 10, 3, 12, 0, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    internal static DocumentPropertyService Service(Store store, TimeSpan? timeout = null) => new(store, NullLogger<DocumentPropertyService>.Instance, new Clock(), timeout);
    private static async Task<DocumentPropertyReview> Review(DocumentPropertyService service, Store store) =>
        (await service.ReviewAsync(Scope, store.Current!, Draft(store.Current!) with { Values = store.Current!.Values with { Description = "Updated" } }, default))!;

    [Fact]
    public async Task ApprovedReviewSavesOnceAndReturnsActualProviderSnapshot()
    {
        var store = new Store(); var service = Service(store); var review = await Review(service, store);
        var result = await service.SaveAsync(review, [], default);
        Assert.Equal(DocumentPropertyWriteOutcome.Saved, result.Outcome); Assert.Equal(1, store.Saves); Assert.Equal("Updated", result.Snapshot!.Values.Description);
    }

    [Fact]
    public async Task ChangedFullBaselineWithSameTimestampCannotOverwriteAnotherEditor()
    {
        var store = new Store(); var service = Service(store); var review = await Review(service, store);
        store.Current = store.Current! with { Values = store.Current!.Values with { Description = "Concurrent" } };
        var result = await service.SaveAsync(review, [], default);
        Assert.Equal(DocumentPropertyWriteOutcome.Conflict, result.Outcome); Assert.Equal(0, store.Saves); Assert.Equal("Updated", review.Draft.Values.Description);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokedOriginOrFactsDenyWithoutCallingWrite(bool origin)
    {
        var store = new Store(); var service = Service(store); var review = await Review(service, store);
        if (origin) store.Denied = true; else store.CurrentFacts = null;
        Assert.Equal(DocumentPropertyWriteOutcome.Denied, (await service.SaveAsync(review, [], default)).Outcome); Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task ChangedCountryFactsRequireAnotherReviewEvenIfCallerPreviouslyAcceptedAllIssues()
    {
        var store = new Store(); var service = Service(store); var review = await Review(service, store);
        store.CurrentFacts = Facts() with { CountryConfirmationRequired = true };
        var result = await service.SaveAsync(review, Enum.GetValues<DocumentPropertyIssue>().ToImmutableArray(), default);
        Assert.Equal(DocumentPropertyWriteOutcome.ReviewRequired, result.Outcome); Assert.Contains(DocumentPropertyIssue.CountryMismatch, result.Review!.Validation.Confirmations); Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task MissingNumberCannotBeApprovedIntoWriteWithoutExplicitNoNumberNewReview()
    {
        var store = new Store(); var service = Service(store); var draft = Draft(store.Current!) with { Values = store.Current!.Values with { Number = "" }, NoNumber = false };
        var review = (await service.ReviewAsync(Scope, store.Current!, draft, default))!;
        Assert.Equal(DocumentPropertyWriteOutcome.ReviewRequired, (await service.SaveAsync(review, review.Validation.Confirmations, default)).Outcome); Assert.Equal(0, store.Saves);
        var renewed = (await service.ReviewAsync(Scope, store.Current!, draft with { NoNumber = true }, default))!;
        Assert.Equal(DocumentPropertyWriteOutcome.Saved, (await service.SaveAsync(renewed, renewed.Validation.Confirmations, default)).Outcome); Assert.Equal(1, store.Saves);
    }

    [Fact]
    public async Task ForgedValidationDoesNotBypassRulesOrConfirmations()
    {
        var store = new Store(); var service = Service(store); var review = await Review(service, store);
        var forged = review with { Draft = review.Draft with { Values = review.Draft.Values with { Description = new('x', 501) } } };
        Assert.Equal(DocumentPropertyWriteOutcome.ReviewRequired, (await service.SaveAsync(forged, [], default)).Outcome); Assert.Equal(0, store.Saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostOrMalformedReceiptIsUncertainAndNeverAutomaticallyRetried(bool transport)
    {
        var store = new Store { ThrowOnWrite = transport, MissingReceipt = !transport }; var service = Service(store); var review = await Review(service, store);
        var failure = await Assert.ThrowsAsync<DocumentPropertyException>(() => service.SaveAsync(review, [], default));
        Assert.True(failure.MayHaveCommitted); Assert.Equal(1, store.Saves);
    }

    [Fact]
    public async Task CallerCancellationPropagatesAndDoesNotSubmitWrite()
    {
        var store = new Store(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.BeforeRead = async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); };
        using var cancellation = new CancellationTokenSource(); var request = Service(store).ReadAsync(Scope, 1, cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request); Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task CooperativeDeadlineTerminatesReadAsSafeKnownFailure()
    {
        var store = new Store { BeforeRead = token => Task.Delay(Timeout.Infinite, token) };
        var error = await Assert.ThrowsAsync<DocumentPropertyException>(() => Service(store, TimeSpan.FromMilliseconds(40)).ReadAsync(Scope, 1, default));
        Assert.False(error.MayHaveCommitted); Assert.Equal(0, store.Saves);
    }
}
