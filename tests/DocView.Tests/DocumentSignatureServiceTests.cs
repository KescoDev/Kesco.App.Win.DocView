using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>Signing capability, full revision and actual receipt boundaries independent of WPF or SQL.</summary>
public sealed class DocumentSignatureServiceTests
{
    [Theory]
    [InlineData("content")]
    [InlineData("finance")]
    [InlineData("employee")]
    [InlineData("property")]
    public async Task ChangedReviewNeverReachesMutation(string change)
    {
        var store = new Store(); var before = store.Current;
        store.Current = change switch
        {
            "content" => before with { ContentRevision = "changed" },
            "finance" => before with { FinancialRevision = "changed" },
            "employee" => before with { Employees = [new(1, "Operator")] },
            _ => before with { Properties = before.Properties with { Values = before.Properties.Values with { Description = "changed" } } }
        };
        var result = await Service(store).AddAsync(before, Intent(), default);
        Assert.Equal(DocumentSignatureOutcome.Conflict, result.Outcome); Assert.Equal(0, store.Adds);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokedContentOrEmployeeCannotWrite(bool revokeContent)
    {
        var store = new Store(); var before = store.Current;
        if (revokeContent) store.Missing = true;
        var intent = Intent() with { EmployeeForId = revokeContent ? 1 : 999 };
        Assert.Equal(DocumentSignatureOutcome.Denied, (await Service(store).AddAsync(before, intent, default)).Outcome);
        Assert.Equal(0, store.Adds);
    }
    [Fact]
    public async Task ActualActorEmployeeForAndServerIdentityAreRetainedThroughAddAndRemove()
    {
        var store = new Store(); var service = Service(store);
        var receipt = await service.AddAsync(store.Current, Intent() with { EmployeeForId = 2 }, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome); Assert.Equal(71, receipt.Signature!.Id);
        Assert.Equal(1, receipt.Signature.ActorId); Assert.Equal(2, receipt.Signature.EmployeeForId);
        Assert.Equal(Audit, receipt.Signature.SignedAt);
        var removed = await service.RemoveAsync(receipt.Snapshot!, receipt.Signature.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome); Assert.Equal(receipt.Signature, removed.Signature);
        Assert.Empty(removed.Snapshot!.Properties.Signatures); Assert.Equal(1, store.Adds); Assert.Equal(1, store.Removes);
    }
    [Theory]
    [InlineData("missing")]
    [InlineData("actor")]
    [InlineData("kind")]
    [InlineData("scope")]
    public async Task MalformedCommittedReceiptIsUncertainAndIsNeverRetried(string defect)
    {
        var store = new Store { ReceiptDefect = defect }; var service = Service(store);
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => service.AddAsync(store.Current, Intent(), default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, store.Adds);
    }
    [Fact]
    public async Task InconsistentDisplayRowsCannotExposeSigningCapability()
    {
        var store = new Store(); store.Current = store.Current with
        { Rows = [new(71, 1, 1, Audit, DocumentSignatureKind.Primary, "", "", "", true)] };
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => Service(store).ReadAsync(store.Current.Scope, default));
        Assert.False(error.MayHaveCommitted); Assert.Equal(0, store.Adds);
    }
    [Fact]
    public async Task SyntheticAuditRowCannotBeRemoved()
    {
        var store = new Store(); store.Current = store.Current with
        { Rows = [new(-1, 1, 1, Audit, null, "Creator", "", "", false)] };
        Assert.Equal(DocumentSignatureOutcome.Denied, (await Service(store).RemoveAsync(store.Current, -1, false, default)).Outcome);
        Assert.Equal(0, store.Removes);
    }
    [Theory]
    [InlineData(DocumentSignatureKind.Primary, "Документ подписан")]
    [InlineData(DocumentSignatureKind.Final, "Работа завершена")]
    [InlineData(DocumentSignatureKind.Annul, "Изображение аннулировано")]
    public async Task AbsentMessageTemplateUsesSemanticFallbackWithoutSending(DocumentSignatureKind kind, string expected)
    {
        var store = new Store(); Assert.Equal(expected, await Service(store).ReadMessageTextAsync(store.Current.Scope, kind, default));
        Assert.Equal(0, store.Adds); Assert.Equal(0, store.Removes);
    }
    [Fact]
    public async Task CallerCancellationAndDependencyDeadlineHaveDistinctSafeOutcomes()
    {
        var store = new Store { WaitRead = true }; using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(store).ReadAsync(store.Current.Scope, cancellation.Token));
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => Service(store, TimeSpan.FromMilliseconds(40)).ReadAsync(store.Current.Scope, default));
        Assert.False(error.MayHaveCommitted); Assert.Equal(0, store.Adds);
    }
    internal static DocumentSignatureService Service(Store store, TimeSpan? timeout = null) => new(store, NullLogger<DocumentSignatureService>.Instance, timeout);
    internal static DocumentSignatureIntent Intent() => new(DocumentSignatureKind.Primary, 1, false, false);
    /// <summary>Deterministic canonical receipt port; defects simulate lost/corrupt provider confirmation after one write.</summary>
    internal sealed class Store : IDocumentSignatureStore
    {
        internal DocumentSignatureSnapshot Current = DocumentSignatureRulesTests.Review();
        internal int Adds, Removes, Reads;
        internal bool Missing, WaitRead;
        internal string? ReceiptDefect;
        internal Func<CancellationToken, Task>? BeforeAdd { get; set; }
        internal Func<CancellationToken, Task>? BeforeRead { get; set; }
        internal bool FailAdd { get; set; }
        internal DocumentSignatureException? RemoveFailure { get; set; }
        public async Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token)
        {
            Reads++; if (BeforeRead is { } before) await before(token);
            if (WaitRead) await Task.Delay(Timeout.InfiniteTimeSpan, token);
            token.ThrowIfCancellationRequested(); return Missing ? null : Current;
        }
        public async Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token)
        {
            Adds++; if (BeforeAdd is { } before) await before(token);
            if (FailAdd) throw new IOException("Simulated transport failure");
            var signature = new DocumentPropertySignature(71, expected.Scope.ImageId, expected.Properties.ActorId,
                intent.EmployeeForId, Audit, (byte)intent.Kind, null, null, null, null, null, null);
            Current = Current with
            {
                Properties = Current.Properties with { Signatures = Current.Properties.Signatures.Add(signature) },
                Rows = Current.Rows.Add(new(signature.Id, signature.ActorId, signature.EmployeeForId, signature.SignedAt, intent.Kind, "", "", "", true))
            };
            var receipt = new DocumentSignatureReceipt(DocumentSignatureOutcome.Committed, signature, Scope: expected.Scope, Snapshot: Current);
            return ReceiptDefect switch
            {
                "missing" => receipt with { Snapshot = null },
                "actor" => receipt with { Signature = signature with { ActorId = 999 } },
                "kind" => receipt with { Signature = signature with { Kind = 2 } },
                "scope" => receipt with { Scope = expected.Scope with { DocumentId = 999 } },
                _ => receipt
            };
        }
        public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int signatureId, bool removeConfirmationTransactions, CancellationToken token)
        {
            Removes++; if (RemoveFailure is { } error) throw error;
            var signature = Current.Properties.Signatures.Single(x => x.Id == signatureId);
            Current = Current with { Properties = Current.Properties with { Signatures = Current.Properties.Signatures.Remove(signature) }, Rows = Current.Rows.RemoveAll(x => x.Id == signatureId) };
            return Task.FromResult(new DocumentSignatureReceipt(DocumentSignatureOutcome.Committed, signature, Scope: expected.Scope, Snapshot: Current));
        }
        public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<string?>(null);
    }
}
