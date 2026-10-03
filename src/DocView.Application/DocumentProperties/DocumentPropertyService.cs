using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Provider boundary for exact-origin property reads, current validation facts and atomic conditional writes.</summary>
/// <remarks>No connection/transaction escapes the provider. Save locks/rechecks original fields/person/capability
/// facts and authorization until commit; derived/signed persons and original trigger side effects are preserved.
/// A transport/commit error can leave the outcome unknown, and must never trigger an automatic write retry.</remarks>
public interface IDocumentPropertyStore
{
    /// <summary>Returns the current immutable property baseline or null when this exact origin is no longer authorized.</summary>
    Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Resolves current type/country facts for the captured draft without writing or changing the found set.</summary>
    Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token);
    /// <summary>Atomically compares the full baseline and writes metadata plus editable position-zero people.</summary>
    /// <returns>Committed canonical snapshot, a conflict/denied outcome, or unchanged snapshot for a no-op.</returns>
    Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token);
}

/// <summary>Property transaction outcome; conflict/denial are distinct from an unconfirmed commit.</summary>
public enum DocumentPropertyWriteOutcome
{
    /// <summary>The mutation committed and includes its actual normalized snapshot.</summary>
    Saved,
    /// <summary>No metadata/person values changed.</summary>
    Unchanged,
    /// <summary>The original property/person/capability baseline changed; retain the draft.</summary>
    Conflict,
    /// <summary>The captured origin or edit permission is no longer available.</summary>
    Denied,
    /// <summary>Facts/confirmation decisions changed; the user must review the returned captured draft again.</summary>
    ReviewRequired
}

/// <summary>Captured draft and facts approved together; UI edits must create another review instead of modifying this one.</summary>
public sealed record DocumentPropertyReview(DocumentReadContext Context, DocumentPropertySnapshot Original,
    DocumentPropertyDraft Draft, DocumentPropertyFacts Facts, DocumentPropertyValidation Validation);

/// <summary>Confirmed write result; optional renewed review lets the View retain input while resolving changed facts.</summary>
public sealed record DocumentPropertyWrite(DocumentPropertyWriteOutcome Outcome, DocumentPropertySnapshot? Snapshot = null,
    DocumentPropertyReview? Review = null);

/// <summary>Safe failure for property operations; the owner must reconcile an uncertain write before retrying.</summary>
public sealed class DocumentPropertyException(string reference, bool mayHaveCommitted) : Exception(
    mayHaveCommitted ? "Результат сохранения не подтверждён. Обновите реквизиты перед повторной записью." : "Не удалось выполнить операцию с реквизитами документа.")
{
    /// <summary>Correlation reference to structured diagnostics, without document text or provider details.</summary>
    public string DiagnosticReference { get; } = reference;
    /// <summary>True when a write may already have committed; cancellation also requires write reconciliation.</summary>
    public bool MayHaveCommitted { get; } = mayHaveCommitted;
}

/// <summary>B11 property read/review/save orchestration, independent of UI and the database implementation.</summary>
/// <remarks>The property ViewModel owns/awaits calls and serializes its commands. Service never captures a UI context.
/// Reads have finite deadlines, writes never retry, approval binds to one immutable review, and provider CAS closes
/// the final read/write race. Confirmation cancellation is handled before SaveAsync and therefore cannot mutate data.
/// SQL provider and complete stage wiring/coverage are separately tracked in the B11 assignment.</remarks>
public sealed class DocumentPropertyService(IDocumentPropertyStore store, ILogger<DocumentPropertyService> logger,
    TimeProvider? clock = null, TimeSpan? timeout = null)
{
    /// <summary>Loads the exact-origin editor baseline; it does not create a draft or grant permissions.</summary>
    public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) =>
        RunAsync("Properties.Read", documentId, false, async ct => Validate(await store.ReadAsync(context, documentId, ct).ConfigureAwait(false), documentId), token);

    /// <summary>Evaluates current facts for an immutable draft and produces explicit blocking/confirmation decisions.</summary>
    public Task<DocumentPropertyReview?> ReviewAsync(DocumentReadContext context, DocumentPropertySnapshot original,
        DocumentPropertyDraft draft, CancellationToken token) => RunAsync("Properties.Review", original.DocumentId, false, async ct =>
        {
            Validate(original, original.DocumentId);
            var facts = await store.ReadFactsAsync(context, original.DocumentId, draft, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return facts is null ? null : Review(context, original, draft, facts);
        }, token);

    /// <summary>Rechecks the captured review, then submits one conditional atomic write after all confirmations are accepted.</summary>
    /// <remarks>Returns Conflict/Denied/ReviewRequired without writing. A changed input is a new review, never an
    /// added confirmation on this one. MissingNumber requires explicit NoNumber input and a renewed review.</remarks>
    public Task<DocumentPropertyWrite> SaveAsync(DocumentPropertyReview approved,
        ImmutableArray<DocumentPropertyIssue> acceptedConfirmations, CancellationToken token) =>
        RunAsync("Properties.Save", approved.Original.DocumentId, true, async ct =>
        {
            if (acceptedConfirmations.IsDefault) throw new ArgumentException("Explicit confirmation decisions are required.", nameof(acceptedConfirmations));
            var checkedReview = Review(approved.Context, approved.Original, approved.Draft, approved.Facts);
            if (!checkedReview.Validation.IsValid || checkedReview.Validation.Confirmations.Contains(DocumentPropertyIssue.MissingNumber) ||
                !checkedReview.Validation.Confirmations.All(acceptedConfirmations.Contains))
                return new(DocumentPropertyWriteOutcome.ReviewRequired, Review: checkedReview);
            var current = Validate(await store.ReadAsync(approved.Context, approved.Original.DocumentId, ct).ConfigureAwait(false), approved.Original.DocumentId);
            if (current is null) return new(DocumentPropertyWriteOutcome.Denied);
            if (!approved.Original.HasSameRevision(current)) return new(DocumentPropertyWriteOutcome.Conflict, current);
            var facts = await store.ReadFactsAsync(approved.Context, current.DocumentId, approved.Draft, ct).ConfigureAwait(false);
            if (facts is null) return new(DocumentPropertyWriteOutcome.Denied);
            var latest = Review(approved.Context, current, approved.Draft, facts);
            if (facts != approved.Facts || !latest.Validation.IsValid ||
                !latest.Validation.Confirmations.All(acceptedConfirmations.Contains)) return new(DocumentPropertyWriteOutcome.ReviewRequired, Review: latest);
            ct.ThrowIfCancellationRequested();
            var receipt = await store.SaveAsync(approved.Context, latest, ct).ConfigureAwait(false);
            if (receipt.Outcome is DocumentPropertyWriteOutcome.Saved or DocumentPropertyWriteOutcome.Unchanged)
            {
                if (Validate(receipt.Snapshot, current.DocumentId) is null) throw new InvalidDataException("Property receipt has no snapshot.");
            }
            if (receipt.Outcome == DocumentPropertyWriteOutcome.ReviewRequired)
            {
                var baseline = Validate(receipt.Snapshot, current.DocumentId) ?? current;
                var updatedFacts = await store.ReadFactsAsync(approved.Context, current.DocumentId, approved.Draft, ct).ConfigureAwait(false);
                return updatedFacts is null ? new(DocumentPropertyWriteOutcome.Denied) :
                    receipt with { Review = Review(approved.Context, baseline, approved.Draft, updatedFacts) };
            }
            return receipt;
        }, token);

    /// <summary>Captures one local business day for a pure review without requiring the presentation Dispatcher.</summary>
    private DocumentPropertyReview Review(DocumentReadContext context, DocumentPropertySnapshot original,
        DocumentPropertyDraft draft, DocumentPropertyFacts facts) => new(context, original, draft, facts,
        DocumentPropertyRules.Review(original, draft, facts, DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime)));

    /// <summary>Rejects malformed or cross-document snapshots before they can become an editor's concurrency baseline.</summary>
    internal static DocumentPropertySnapshot? Validate(DocumentPropertySnapshot? snapshot, int documentId)
    {
        if (snapshot is not null && (snapshot.DocumentId != documentId || snapshot.ActorId <= 0 || snapshot.Values is null || snapshot.Values.TypeId <= 0 ||
            snapshot.Values.Name is null || snapshot.Values.Number is null || snapshot.Values.Description is null ||
            snapshot.Values.Name.Length > 100 || snapshot.Values.Number.Length > 50 || snapshot.Values.Description.Length > 500 ||
            snapshot.Values.Date != (snapshot.PersistedDate is { } date ? DateOnly.FromDateTime(date) : null) ||
            snapshot.Persons.IsDefault || snapshot.Persons.Length > 1024 || snapshot.Persons.Any(x => x.Id <= 0 || x.PersonId <= 0) ||
            snapshot.Signatures.IsDefault || snapshot.Signatures.Length > 4096 || snapshot.Signatures.Any(x => x.Id <= 0 || x.ActorId <= 0 || x.EmployeeForId <= 0) ||
            (snapshot.AllowedFields & ~DocumentPropertyFields.All) != 0)) throw new InvalidDataException("Invalid property snapshot.");
        return snapshot;
    }

    /// <summary>Owns one finite deadline and logs only identities/timing/outcome; never retries a possibly committed write.</summary>
    private async Task<T> RunAsync<T>(string operation, int documentId, bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        using var deadline = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        string reference = Guid.NewGuid().ToString("N"), outcome = "Failed"; var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = reference, ["Operation"] = operation, ["DocumentId"] = documentId, ["Provider"] = store.GetType().Name });
        logger.LogInformation("Property operation started");
        try
        {
            linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false);
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = result is DocumentPropertyWrite receipt ? receipt.Outcome.ToString() : result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = write ? "CancelledReconcile" : "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = write ? "TimedOutReconcile" : "TimedOut"; throw new DocumentPropertyException(reference, write); }
        catch (DocumentPropertyException error)
        {
            outcome = error.MayHaveCommitted ? "Uncertain" : "FailedBeforeCommit";
            logger.LogWarning("Property dependency failed; reconcile {Reconcile}; diagnostic {DiagnosticReference}", error.MayHaveCommitted, error.DiagnosticReference);
            throw;
        }
        catch (Exception error)
        {
            logger.LogError(error, "Property operation failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentPropertyException(reference, write);
        }
        finally { logger.LogInformation("Property operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
