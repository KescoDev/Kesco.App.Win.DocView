using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Signature persistence contract; full captured facts are preflighted and original commands have independent authorized receipts.</summary>
public interface IDocumentSignatureStore
{
    /// <summary>Reads bounded original display/capability rows and current substitutions for the exact authorized content.</summary>
    Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token);
    /// <summary>Adds an ordinary signature, preserving server actual actor/date; stamps use IDocumentStampPlacementStore instead.</summary>
    Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token);
    /// <summary>Removes confirmed financial rows first when explicitly chosen, then one real signature as a separate original command.</summary>
    Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int signatureId, bool removeConfirmationTransactions, CancellationToken token);
    /// <summary>Resolves the existing type/kind localized message template; no document body or recipients are generated here.</summary>
    Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token);
}

/// <summary>Explicit signature mutation outcome, independent of subsequent messages/read marks/work completion.</summary>
public enum DocumentSignatureOutcome
{
    /// <summary>The one mutation committed and its actual identity/revision was confirmed.</summary>
    Committed,
    /// <summary>Captured content/person/signature/employee/financial facts changed; nothing was written.</summary>
    Conflict,
    /// <summary>Target or current action permission is unavailable.</summary>
    Denied
}

/// <summary>Committed add/remove receipt; signature revision is the actual server row, not input/audit pseudo-row.</summary>
public sealed record DocumentSignatureReceipt(DocumentSignatureOutcome Outcome,
    DocumentPropertySignature? Signature = null, int RemovedConfirmationTransactions = 0, DocumentSignatureScope? Scope = null,
    DocumentSignatureSnapshot? Snapshot = null);

/// <summary>Safe signature dependency error; uncertain writes require explicit reconciliation before any new attempt.</summary>
public sealed class DocumentSignatureException : Exception
{
    /// <summary>Safe reference to centralized diagnostics, never a SQL error or document text.</summary>
    public string DiagnosticReference { get; }
    /// <summary>Commit/receipt may be unknown; automatic retry is forbidden.</summary>
    public bool MayHaveCommitted { get; }
    /// <summary>Independently verified financial prefix only; its signature step did not produce a complete receipt.</summary>
    public int RemovedConfirmationTransactions { get; }
    /// <summary>Captures closed effect uncertainty and a bounded count without retaining SQL or financial rows.</summary>
    public DocumentSignatureException(string reference, bool mayHaveCommitted, int removedConfirmationTransactions = 0)
        : base(removedConfirmationTransactions > 0
            ? $"Подтверждено удаление финансовых операций: {removedConfirmationTransactions}. Снятие подписи не подтверждено. Обновите данные перед повторным действием."
            : mayHaveCommitted ? "Результат изменения подписи не подтверждён. Обновите подписи перед повторной записью."
            : "Не удалось выполнить операцию с подписью документа.")
    {
        if (removedConfirmationTransactions is < 0 or > 4096 || !mayHaveCommitted && removedConfirmationTransactions != 0)
            throw new ArgumentOutOfRangeException(nameof(removedConfirmationTransactions));
        DiagnosticReference = reference; MayHaveCommitted = mayHaveCommitted;
        RemovedConfirmationTransactions = removedConfirmationTransactions;
    }
}

/// <summary>B11 signature read/add/remove workflows; UI/save-dirty guards and post-commit actions remain explicit owning steps.</summary>
/// <remarks>Caller owns every returned task. No UI context, blocking calls or timers. One finite dependency deadline;
/// reads honor late cancellation, confirmed write receipts survive it. Service performs pure checks plus current
/// review comparison; provider preserves original separate commands and verifies actual effects independently.
/// Preflight is not atomic with a later command. No implicit retry. Financial deletion may survive a later
/// signature failure; typed partial errors quarantine history instead of claiming rollback (DIV-073).</remarks>
public sealed class DocumentSignatureService(IDocumentSignatureStore store, ILogger<DocumentSignatureService> logger,
    TimeSpan? timeout = null)
{
    /// <summary>Reads the exact content capability snapshot without marking read or opening a message.</summary>
    public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token) =>
        Run("Signature.Read", scope, false, async ct => Validate(await store.ReadAsync(scope, ct).ConfigureAwait(false), scope), token);

    /// <summary>Rechecks one immutable signing review and executes at most one provider add.</summary>
    public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token) =>
        Run("Signature.Add", expected.Scope, true, async ct =>
        {
            Validate(expected, expected.Scope);
            if (intent.Kind is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal) return new(DocumentSignatureOutcome.Denied);
            if (!DocumentSignatureRules.CanAdd(expected, intent)) return new(DocumentSignatureOutcome.Denied);
            var current = Validate(await store.ReadAsync(expected.Scope, ct).ConfigureAwait(false), expected.Scope);
            if (current is null) return new(DocumentSignatureOutcome.Denied);
            if (!expected.HasSameRevision(current)) return new(DocumentSignatureOutcome.Conflict);
            ct.ThrowIfCancellationRequested(); var receipt = await store.AddAsync(expected, intent, ct).ConfigureAwait(false);
            ValidateReceipt(receipt, expected.Scope);
            if (receipt.Outcome == DocumentSignatureOutcome.Committed && (receipt.Signature!.Kind != (byte)intent.Kind ||
                receipt.Signature.EmployeeForId != intent.EmployeeForId || receipt.Signature.ActorId != expected.Properties.ActorId ||
                expected.Properties.Signatures.Any(x => x.Id == receipt.Signature.Id) || receipt.RemovedConfirmationTransactions != 0 ||
                receipt.Snapshot!.Properties.Signatures.SingleOrDefault(x => x.Id == receipt.Signature.Id) != receipt.Signature ||
                !receipt.Snapshot.Properties.Signatures.Where(x => x.Id != receipt.Signature.Id).SequenceEqual(expected.Properties.Signatures)))
                throw new InvalidDataException("Invalid added signature receipt.");
            return receipt;
        }, token);

    /// <summary>Rechecks one removable signature/explicit financial choice; original financial prefix may survive a later failure.</summary>
    public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int signatureId,
        bool removeConfirmationTransactions, CancellationToken token) => Run("Signature.Remove", expected.Scope, true, async ct =>
    {
        Validate(expected, expected.Scope);
        if (!DocumentSignatureRules.CanRemove(expected, signatureId, removeConfirmationTransactions)) return new(DocumentSignatureOutcome.Denied);
        var current = Validate(await store.ReadAsync(expected.Scope, ct).ConfigureAwait(false), expected.Scope);
        if (current is null) return new(DocumentSignatureOutcome.Denied);
        if (!expected.HasSameRevision(current)) return new(DocumentSignatureOutcome.Conflict);
        var original = expected.Properties.Signatures.SingleOrDefault(x => x.Id == signatureId);
        if (original is null) return new(DocumentSignatureOutcome.Denied);
        ct.ThrowIfCancellationRequested(); var receipt = await store.RemoveAsync(expected, signatureId, removeConfirmationTransactions, ct).ConfigureAwait(false);
        ValidateReceipt(receipt, expected.Scope);
        if (receipt.Outcome == DocumentSignatureOutcome.Committed && (receipt.Signature != original ||
            receipt.RemovedConfirmationTransactions != (removeConfirmationTransactions ? expected.ConfirmationTransactionCount : 0) ||
            !receipt.Snapshot!.Properties.Signatures.SequenceEqual(expected.Properties.Signatures.Where(x => x.Id != signatureId))))
            throw new InvalidDataException("Invalid removed signature receipt.");
        return receipt;
    }, token);

    /// <summary>Returns the original configured message or a semantic fallback after confirmed signing; never sends a message.</summary>
    public Task<string> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) =>
        Run("Signature.MessageText", scope, false, async ct =>
        {
            var value = await store.ReadMessageTextAsync(scope, kind, ct).ConfigureAwait(false);
            if (value?.Length > 2000) throw new InvalidDataException("Signature message template exceeds the existing message limit.");
            return string.IsNullOrEmpty(value) ? kind switch
            { DocumentSignatureKind.Final => "Работа завершена", DocumentSignatureKind.Annul => "Изображение аннулировано", _ => "Документ подписан" } : value;
        }, token);

    /// <summary>Rejects forged/cross-content/unbounded snapshots before exposing capability or using them as a write baseline.</summary>
    private static DocumentSignatureSnapshot? Validate(DocumentSignatureSnapshot? value, DocumentSignatureScope scope)
    {
        if (value is null) return null;
        DocumentPropertyService.Validate(value.Properties, scope.DocumentId);
        if (value.Scope != scope || value.Properties.DocumentId != scope.DocumentId || value.Properties.ActorId <= 0 ||
            value.Properties.Persons.IsDefault || value.Properties.Signatures.IsDefault || value.Properties.Signatures.Length > 4096 ||
            value.Rows.IsDefault || value.Rows.Length > 4098 || value.Employees.IsDefault || value.Employees.Length is < 1 or > 256 ||
            value.Employees.Any(x => x.Id <= 0 || x.Caption is null || x.Caption.Length > 200) || value.Employees.Select(x => x.Id).Distinct().Count() != value.Employees.Length ||
            value.Rows.Any(x => x.Id < -1 || x.ActorId <= 0 || x.EmployeeForId <= 0 || x.Id > 0 && (x.Kind is null || !Enum.IsDefined(x.Kind.Value))) ||
            value.Rows.Select(x => x.Id).Distinct().Count() != value.Rows.Length ||
            value.Rows.Any(x => x.Id <= 0 && (x.Kind is not null || x.CanRemove)) ||
            value.AddCapability is < -1 or > 2 || value.ContentRevision is null || value.ContentRevision.Length is 0 or > 1_048_576 ||
            value.FinancialRevision is null || value.FinancialRevision.Length > 2_097_152 || value.ConfirmationTransactionCount is < 0 or > 4096)
            throw new InvalidDataException("Invalid signature review snapshot.");
        var actual = value.Properties.Signatures.Where(x => x.ImageId == scope.ImageId).ToDictionary(x => x.Id);
        var rows = value.Rows.Where(x => x.Id > 0).ToArray();
        if (rows.Length != actual.Count || rows.Any(x => !actual.TryGetValue(x.Id, out var original) ||
            original.ActorId != x.ActorId || original.EmployeeForId != x.EmployeeForId || original.SignedAt != x.At || original.Kind != (byte)x.Kind!))
            throw new InvalidDataException("Signature display and revision records disagree.");
        return value;
    }
    /// <summary>Shared B11/B12 receipt boundary; malformed committed state is an uncertain outcome, never retry permission.</summary>
    internal static void ValidateReceipt(DocumentSignatureReceipt receipt, DocumentSignatureScope scope)
    {
        if (!Enum.IsDefined(receipt.Outcome) || receipt.RemovedConfirmationTransactions < 0 ||
            receipt.Outcome == DocumentSignatureOutcome.Committed && (receipt.Scope != scope || receipt.Signature is not { Id: > 0 } row || row.ImageId != scope.ImageId) ||
            receipt.Outcome != DocumentSignatureOutcome.Committed && (receipt.Scope is not null || receipt.Signature is not null || receipt.Snapshot is not null || receipt.RemovedConfirmationTransactions != 0))
            throw new InvalidDataException("Invalid signature mutation receipt.");
        if (receipt.Outcome == DocumentSignatureOutcome.Committed && Validate(receipt.Snapshot, scope) is null)
            throw new InvalidDataException("Missing committed signature snapshot.");
    }

    /// <summary>Bounds dependency time and records only safe IDs, operation, provider, outcome and elapsed time.</summary>
    private async Task<T> Run<T>(string operation, DocumentSignatureScope target, bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.DocumentId);
        if (target.ImageId is <= 0) throw new ArgumentOutOfRangeException(nameof(target));
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        string id = Guid.NewGuid().ToString("N"), outcome = "Failed"; var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = id,
            ["Operation"] = operation,
            ["DocumentId"] = target.DocumentId,
            ["ImageId"] = target.ImageId,
            ["Provider"] = store.GetType().Name
        });
        logger.LogInformation("Signature operation started");
        try
        {
            linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false);
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = result is DocumentSignatureReceipt receipt ? receipt.Outcome.ToString() : result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = write ? "CancelledReconcile" : "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentSignatureException(id, write); }
        catch (DocumentSignatureException error) { outcome = error.MayHaveCommitted ? "Uncertain" : "FailedBeforeCommit"; throw; }
        catch (Exception error) { logger.LogError(error, "Signature operation failed: {ExceptionType}", error.GetType().Name); throw new DocumentSignatureException(id, write); }
        finally { logger.LogInformation("Signature operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
