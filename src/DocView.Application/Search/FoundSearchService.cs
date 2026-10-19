using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Current-principal found-list persistence, independent of DBMS and UI framework.</summary>
public interface IFoundSearchStore
{
    /// <summary>Atomically applies authorized matches to the caller's own result set. Null means no unique current operator.</summary>
    /// <remarks>Provider rechecks identity/document access. Cancellation before commit rolls back; after commit the
    /// confirmed receipt wins. Uncertain writes require a read before any explicit retry. No automatic retry.</remarks>
    Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token);
    /// <summary>Applies an already reviewed typed AND query atomically; unrestricted requests require caller acknowledgement.</summary>
    Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token);
    /// <summary>Returns only currently visible found documents, bounded by the requested page; never changes read state.</summary>
    Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token);
}

/// <summary>Optional current-operator found-membership editing port, independent of document deletion and search criteria.</summary>
public interface IFoundResultEditor
{
    /// <summary>Atomically removes one captured document ID from the operator's found set; no-op when absent.</summary>
    /// <remarks>Rechecks identity/access inside the transaction. Never deletes the document, work membership or a saved query.</remarks>
    Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token);
}

/// <summary>Safe persistence failure for search; the UI must reconcile before offering another mutation.</summary>
public sealed class FoundSearchException(Guid operationId, bool commitOutcomeUnknown)
    : Exception("Не удалось обновить найденные документы. Обновите результаты.")
{
    /// <summary>Correlation with centralized database diagnostics, without SQL or connection information.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Whether the database commit may already have happened despite the failed response.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
}

/// <summary>Missing audited integration capability, detected before any found-set mutation; never treated as an empty result.</summary>
public sealed class FoundSearchDependencyException : Exception
{
    /// <summary>Reports an unavailable legacy employee hierarchy without exposing provider SQL or connection data.</summary>
    public FoundSearchDependencyException() : base("Поиск сообщений от руководителей/подчинённых недоступен: исходная иерархия сотрудников отсутствует или недоступна.") { }
}

/// <summary>Search/set-operation use case used by the found-list controller and non-UI contract tests.</summary>
/// <remarks>Caller owns and serializes mutations. No UI context; cancellation and a 30-second dependency deadline
/// propagate to the provider. Committed receipts are retained even if cancellation arrives after commit.
/// Only safe operation IDs/counts/types and duration are logged; no criteria or document titles.</remarks>
public sealed class FoundSearchService(IFoundSearchStore store, ILogger<FoundSearchService> logger, TimeSpan? timeout = null)
{
    /// <summary>Whether the selected provider implements the legacy single-row remove-from-found action.</summary>
    public bool SupportsRemoval => store is IFoundResultEditor;
    /// <summary>Removes one positive captured identity using the same observed deadline and confirmed-receipt contract as search.</summary>
    public Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token)
    {
        if (documentId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (store is not IFoundResultEditor editor) throw new NotSupportedException("Found removal is unavailable.");
        return RunAsync("Found.Remove", async ct =>
        {
            var receipt = await editor.RemoveAsync(documentId, ct).ConfigureAwait(false);
            ValidateReceipt(receipt); return receipt;
        }, token);
    }
    /// <summary>Applies the captured typed criterion and validates the confirmed receipt without retrying.</summary>
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync("Found.Search", async ct =>
        {
            var result = await store.SearchAsync(request, ct).ConfigureAwait(false);
            ValidateReceipt(result);
            return result;
        }, token);
    }
    /// <summary>Executes the captured reviewed criteria with the same deadline, transaction and receipt contract as ID search.</summary>
    public Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync("Found.SearchCriteria", async ct =>
        {
            var result = await store.SearchCriteriaAsync(request, ct).ConfigureAwait(false);
            ValidateReceipt(result);
            return result;
        }, token);
    }
    /// <summary>Validates committed counts and records DIV-013 without throwing away the confirmed legacy result.</summary>
    private void ValidateReceipt(FoundSearchReceipt? result)
    {
        if (result is null) return;
        if (result.Count < 0 || result.MissingContentCount < 0 || result.MissingContentCount > result.Count ||
            result.SignatureWithoutFormCount < 0 || result.SignatureWithoutFormCount > result.Count)
            throw new InvalidDataException("Invalid found count.");
        if (result.MissingContentCount > 0)
            logger.LogError("Document content integrity violation in found results: {MissingContentCount} of {Count}", result.MissingContentCount, result.Count);
        if (result.SignatureWithoutFormCount > 0)
            logger.LogError("Completion signature without electronic form in found results: {SignatureWithoutFormCount} of {Count}", result.SignatureWithoutFormCount, result.Count);
    }

    /// <summary>Reads a bounded page and rejects cancelled, oversized or duplicate provider results.</summary>
    public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token) => RunAsync("Found.Read", async ct =>
    {
        var result = await store.ReadAsync(page, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0) ||
            result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid found page.");
        return result;
    }, token);

    /// <summary>Owns the dependency deadline and records safe terminal outcome; never retries a mutation.</summary>
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Found operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Found search deadline exceeded."); }
        catch (Exception error) { logger.LogError(error,"Found operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Found operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
