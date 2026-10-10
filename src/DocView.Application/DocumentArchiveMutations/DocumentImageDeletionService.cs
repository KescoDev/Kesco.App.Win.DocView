using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Provider-owned exact deletion and durable recovery; no caller-supplied SQL/file cleanup is accepted.</summary>
/// <remarks>Boundary rechecks current facts and records its operation proof, has finite bounded
/// concurrency, and never repeats a mutation on recovery. Native preflight/local reservations are not
/// cross-client CAS: the original procedure remains final authority. Native implementation preserves the original
/// image-delete procedure/parameters and server-owned audit/transaction effects. Stand implementation is
/// explicit and never claims SQL or physical deletion parity.</remarks>
public interface IDocumentImageDeletionBoundary
{
    /// <summary>Explicit provenance; a simulator cannot authorize native actions by matching numeric IDs.</summary>
    DocumentSaveBackend Backend { get; }
    /// <summary>Whether this exact provider has a complete deletion/intent/proof contract; unavailable means no writes.</summary>
    bool CanDeleteImages { get; }
    /// <summary>Reads current full authorized facts without files, side effects or archive byte loading.</summary>
    Task<DocumentMergeFacts?> ReadDeletionFactsAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Consumes one immutable confirmed intent; same-ID duplicates return exact proof, never repeat effects.</summary>
    Task<DocumentImageDeletionResult> DeleteImageOnceAsync(DocumentImageDeletionRequest request, CancellationToken token);
    /// <summary>Reads historical evidence for this exact origin/operation only; never retries a write or guesses IDs.</summary>
    Task<DocumentImageDeletionReceipt?> RecoverImageDeletionAsync(DocumentReadContext origin, Guid operationId, CancellationToken token);
}

/// <summary>Optional read-only durable outcomes, including a retained refusal before dispatch.</summary>
/// <remarks>The provider checks the exact actor/origin/document/image/operation against its retained capture.
/// Missing evidence returns null; recovery never invokes deletion or infers success from current absence.</remarks>
public interface IDocumentImageDeletionRecoveryOutcomeReader
{
    /// <summary>Reads one exact historical result without acquiring write authority or replaying a mutation.</summary>
    Task<DocumentImageDeletionResult?> ReadImageDeletionOutcomeAsync(DocumentReadContext origin, Guid operationId,
        int documentId, int imageId, CancellationToken token);
}

/// <summary>DB-neutral finite image-deletion workflow used by B13 portable confirmed-target state.</summary>
/// <remarks>One active and sixteen waiting caller-owned tasks; two-minute deadline includes queueing. UI
/// confirmation stays outside this service. Provider rechecks facts and owns durable intent/proof. Missing
/// response, cancellation or recovery evidence is unknown, never replay. No UI context, physical deletion,
/// acquisition cleanup, undo or file-save checkpoint. Common logs contain operation/outcome/time only.</remarks>
public sealed class DocumentImageDeletionService : IAsyncDisposable
{
    private readonly IDocumentImageDeletionBoundary boundary;
    private readonly ILogger logger;
    private readonly DocumentEditingOwnerRegistry? editingOwners;
    // Bounds local demand without promising exclusion against independent legacy clients.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;
    // Publishes accepted drain observations before cancellation callbacks; prevents new work after shutdown begins.
    private readonly object lifetimeSync = new();
    private readonly HashSet<Task> observations = [];
    private readonly CancellationTokenSource lifetime = new();
    private Task? shutdown;
    /// <summary>Binds one finite provider/logger and the root's actual editing registry; headless compositions may omit the registry.</summary>
    public DocumentImageDeletionService(IDocumentImageDeletionBoundary boundary, ILogger<DocumentImageDeletionService> logger,
        DocumentEditingOwnerRegistry? editingOwners = null)
    {
        this.boundary = boundary ?? throw new ArgumentNullException(nameof(boundary));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.editingOwners = editingOwners;
        if (!Enum.IsDefined(boundary.Backend)) throw new ArgumentException("Unknown deletion backend.");
    }
    /// <summary>Explicit current provider capability, independent of a source preview or metadata read.</summary>
    public bool CanDeleteImages => Volatile.Read(ref shutdown) is null && boundary.CanDeleteImages;
    /// <summary>Provenance expected by the owning view and every result.</summary>
    public DocumentSaveBackend Backend => boundary.Backend;

    /// <summary>Reads current confirmation facts under the same queue/deadline, without creating a deletion operation.</summary>
    public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync(Guid.NewGuid(), async ct =>
        {
            if (!boundary.CanDeleteImages) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            CheckOrigin(origin); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
            var facts = await boundary.ReadDeletionFactsAsync(origin, documentId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); facts?.Validate();
            if (facts is not null && (facts.Origin != origin || facts.Properties.DocumentId != documentId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            return facts;
        }, token);

    /// <summary>Submits the confirmed exact target once; every uncertain outcome retains this operation identity.</summary>
    public async Task<DocumentImageDeletionResult> DeleteAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); CheckOrigin(request.Original.Origin);
        try
        {
            return await OwnedAsync(request.OperationId, async ct =>
            {
                if (!boundary.CanDeleteImages) return Rejected(request.OperationId, DocumentSaveIssue.CapabilityUnavailable);
                if (DocumentMergeRules.ReviewImageDeletion(request.Original, request.ImageId) != DocumentArchiveMutationIssue.None)
                    return Rejected(request.OperationId, DocumentSaveIssue.Denied);
                // Join retained exact evidence before acquiring a write reservation; later editor activity cannot turn a completed duplicate into another mutation.
                var prior = await boundary.RecoverImageDeletionAsync(request.Original.Origin, request.OperationId, ct).ConfigureAwait(false);
                if (prior is not null) return Validate(new(request.OperationId, Backend, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, prior),
                    request.OperationId, request.Original.Origin, request.ImageId, request.Original);
                await using var reservation = editingOwners is null ? null : await editingOwners.ReserveImageDeletionAsync(request, ct).ConfigureAwait(false);
                var result = await boundary.DeleteImageOnceAsync(request, ct).ConfigureAwait(false);
                return Validate(result, request.OperationId, request.Original.Origin, request.ImageId, request.Original);
            }, token).ConfigureAwait(false);
        }
        catch (Exception error) { return Unknown(request.OperationId, Issue(error, token)); }
    }

    /// <summary>Performs only exact-ID read-only recovery; the view retains its captured target for validation.</summary>
    public async Task<DocumentImageDeletionResult> RecoverAsync(DocumentReadContext origin, Guid operationId,
        int documentId, int imageId, CancellationToken token)
    {
        CheckOrigin(origin); if (operationId == Guid.Empty || documentId <= 0 || imageId <= 0) throw new ArgumentException("Invalid deletion recovery identity.");
        try
        {
            return await OwnedAsync(operationId, async ct =>
            {
                if (boundary is IDocumentImageDeletionRecoveryOutcomeReader outcomes)
                {
                    var retained = await outcomes.ReadImageDeletionOutcomeAsync(origin, operationId, documentId, imageId, ct).ConfigureAwait(false);
                    if (retained is null) return Unknown(operationId, DocumentSaveIssue.ReconciliationRequired);
                    var validated = Validate(retained, operationId, origin, imageId, null);
                    return validated.Receipt is { } receipt && receipt.Before.Properties.DocumentId != documentId
                        ? Unknown(operationId, DocumentSaveIssue.InvalidReceipt) : validated;
                }
                var proof = await boundary.RecoverImageDeletionAsync(origin, operationId, ct).ConfigureAwait(false);
                if (proof is null) return Unknown(operationId, DocumentSaveIssue.ReconciliationRequired);
                var result = Validate(new(operationId, Backend, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, proof),
                    operationId, origin, imageId, null);
                return proof.Before.Properties.DocumentId == documentId ? result : Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
            }, token).ConfigureAwait(false);
        }
        catch (Exception error) { return Unknown(operationId, Issue(error, token)); }
    }

    /// <summary>Rejects mixed provenance before a boundary call; numeric target equality cannot widen this scope.</summary>
    private void CheckOrigin(DocumentReadContext origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if ((Backend == DocumentSaveBackend.SimulatorArchive) != (origin is SimulatorDocumentContext))
            throw new ArgumentException("Mixed deletion provider origin.");
    }
    /// <summary>Checks all exact result/capture evidence; historical receipts never become current UI authority.</summary>
    private DocumentImageDeletionResult Validate(DocumentImageDeletionResult result, Guid operationId,
        DocumentReadContext origin, int imageId, DocumentMergeFacts? before)
    {
        if (result is null || result.OperationId != operationId || result.Backend != Backend ||
            !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Issue) ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Issue == DocumentSaveIssue.None ||
            result.Outcome == DocumentImageDeletionOutcome.Completed && !result.IsComplete ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Receipt is not null)
            return Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
        if (result.Receipt is { } proof)
        {
            proof.Validate();
            if (proof.OperationId != operationId || proof.Before.Origin != origin || proof.ImageId != imageId ||
                before is not null && !before.HasSameRevision(proof.Before)) return Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
        }
        return result;
    }
    private DocumentImageDeletionResult Unknown(Guid id, DocumentSaveIssue issue) => new(id, Backend, DocumentImageDeletionOutcome.OutcomeUnknown, issue);
    private DocumentImageDeletionResult Rejected(Guid id, DocumentSaveIssue issue) => new(id, Backend, DocumentImageDeletionOutcome.Rejected, issue);
    private DocumentSaveIssue Issue(Exception error, CancellationToken token) => error switch
    {
        DocumentSaveOperationException known => known.Issue,
        OperationCanceledException => token.IsCancellationRequested || lifetime.IsCancellationRequested ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.TimedOut,
        ObjectDisposedException => DocumentSaveIssue.CapabilityUnavailable,
        TimeoutException => DocumentSaveIssue.TimedOut,
        ArgumentException or InvalidDataException => DocumentSaveIssue.InvalidReceipt,
        _ => DocumentSaveIssue.DependencyFailed
    };
    /// <summary>Registers a caller-owned observation before awaiting; shutdown cancels and joins every accepted queue task.</summary>
    private async Task<T> OwnedAsync<T>(Guid operationId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (lifetimeSync)
        {
            ObjectDisposedException.ThrowIf(shutdown is not null, this);
            observations.Add(completion.Task);
        }
        try { return await OwnedCoreAsync(operationId, action, token).ConfigureAwait(false); }
        finally
        {
            lock (lifetimeSync) observations.Remove(completion.Task);
            completion.TrySetResult();
        }
    }
    /// <summary>Owns finite admission/error observation; logging never exposes private metadata or masks the operation failure.</summary>
    private async Task<T> OwnedCoreAsync<T>(Guid operationId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token, lifetime.Token);
        try
        {
            try { logger.LogInformation("Image deletion observation {OperationId} started", operationId); } catch { }
            await gate.WaitAsync(request.Token).ConfigureAwait(false); entered = true;
            var result = await action(request.Token).ConfigureAwait(false);
            outcome = result is DocumentImageDeletionResult deletion ? deletion.Outcome.ToString() : "ReadCompleted"; return result;
        }
        catch (Exception error)
        { try { logger.LogWarning("Image deletion observation {OperationId} failed with {ExceptionType}", operationId, error.GetType().Name); } catch { } throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { logger.LogInformation("Image deletion observation {OperationId} ended: {Outcome}; {ElapsedMs} ms", operationId, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }

    /// <summary>Publishes one shutdown observation, cancels admission/provider work and joins it before disposing synchronization.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion; Task[] pending;
        lock (lifetimeSync)
        {
            if (shutdown is not null) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
            pending = observations.ToArray();
        }
        _ = DrainObservedAsync(completion, pending); return new(shutdown);
    }
    /// <summary>Observes cancellation callbacks and queue completion; each caller retains its actual result/error separately.</summary>
    private async Task DrainObservedAsync(TaskCompletionSource completion, Task[] pending)
    {
        Exception? failure = null;
        try { lifetime.Cancel(); } catch (Exception error) { failure = error; }
        try
        {
            await Task.WhenAll(pending).ConfigureAwait(false); gate.Dispose(); lifetime.Dispose();
            if (failure is null) completion.TrySetResult(); else completion.TrySetException(failure);
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
