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

/// <summary>Safe persistence failure for search; the UI must reconcile before offering another mutation.</summary>
public sealed class FoundSearchException(Guid operationId, bool commitOutcomeUnknown)
    : Exception("Не удалось обновить найденные документы. Обновите результаты.")
{
    /// <summary>Correlation with centralized database diagnostics, without SQL or connection information.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Whether the database commit may already have happened despite the failed response.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
}

/// <summary>Search/set-operation use case used by the found-list controller and non-UI contract tests.</summary>
/// <remarks>Caller owns and serializes mutations. No UI context; cancellation and a 30-second dependency deadline
/// propagate to the provider. Committed receipts are retained even if cancellation arrives after commit.
/// Only safe operation IDs/counts/types and duration are logged; no criteria or document titles.</remarks>
public sealed class FoundSearchService(IFoundSearchStore store, ILogger<FoundSearchService> logger, TimeSpan? timeout = null)
{
    /// <summary>Applies the captured typed criterion and validates the confirmed receipt without retrying.</summary>
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync("Found.Search", async ct =>
        {
            var result = await store.SearchAsync(request, ct).ConfigureAwait(false);
            if (result is { Count: < 0 }) throw new InvalidDataException("Invalid found count.");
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
            if (result is { Count: < 0 }) throw new InvalidDataException("Invalid found count.");
            return result;
        }, token);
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
        using var deadline = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Found operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Found search deadline exceeded."); }
        catch (Exception error) { logger.LogError("Found operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Found operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
