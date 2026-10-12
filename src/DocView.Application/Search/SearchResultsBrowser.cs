using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Read-only main-grid search port: persisted Found and direct saved-query execution share typed access contexts.</summary>
/// <remarks>Providers retain SID/substitution restrictions on every read. No method updates found membership,
/// saved queries, read marks or work placements. Callers await operations and own their cancellation.</remarks>
public interface ISearchResultsReader
{
    /// <summary>Reads one date-descending result page with an ID tie-breaker and one look-ahead row.</summary>
    Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token);
    /// <summary>Rechecks current source membership and returns a visible metadata card, or null after access/membership loss.</summary>
    Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int documentId, CancellationToken token);
    /// <summary>Reads only authorized query names for one node owner; XML remains lazy.</summary>
    Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token);
    /// <summary>Fetches original XML for one authorized saved-query node, without executing it.</summary>
    Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int queryId, CancellationToken token);
    /// <summary>Locates one authorized name's hundred-row page without returning/scanning the full directory.</summary>
    Task<int?> LocateQueryAsync(int employeeId, int queryId, CancellationToken token)
        => throw new NotSupportedException("Saved query location is unavailable.");
}

/// <summary>Validates read-only search navigation, leaving parsing/confirmation and latest-revision publication to MVVM.</summary>
/// <remarks>Used by the main workspace's search-results controller. No UI context is required; cancellation and a
/// 30-second deadline propagate to providers. Calls may overlap; controller request slots bound them. Tasks are
/// owned/awaited by the caller, no retries or background tasks are created. Logs contain no query names/XML/content.</remarks>
public sealed class SearchResultsBrowser(ISearchResultsReader reader, ILogger<SearchResultsBrowser> logger, TimeSpan? timeout = null)
{
    /// <summary>Restores a newly saved node by identity with a bounded provider read; null means revoked/deleted.</summary>
    public Task<int?> LocateQueryAsync(int employeeId, int id, CancellationToken token = default) => RunAsync("SearchResults.LocateQuery", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.LocateQueryAsync(employeeId, id, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result is { } offset && (offset < 0 || offset % 100 != 0)) throw new InvalidDataException("Invalid query offset.");
        return result;
    }, token);
    /// <summary>Reads a bounded page and rejects stale-cancelled, oversized or duplicate results.</summary>
    public Task<FoundDocumentPage> DocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token) => RunAsync("SearchResults.List", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(page);
        var result = await reader.ReadDocumentsAsync(context, page, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0 || x.MainImageId is <= 0) ||
            result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid search result page.");
        return result;
    }, token);
    /// <summary>Loads a captured identity only in the current typed source; null means it is no longer a member.</summary>
    public Task<DocumentDetails?> DetailsAsync(SearchResultsContext context, int id, CancellationToken token) => RunAsync("SearchResults.Card", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.ReadDetailsAsync(context, id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && result.DocumentId != id) throw new InvalidDataException("Mismatched search card.");
        return result;
    }, token);
    /// <summary>Reads lazy saved-query children; the provider owns authorization for represented employees.</summary>
    public Task<SavedQueryPage> QueriesAsync(int employeeId, PageRequest page, CancellationToken token) => RunAsync("SearchResults.Queries", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        ArgumentNullException.ThrowIfNull(page);
        var result = await reader.ReadQueriesAsync(employeeId, page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid query page.");
        return result;
    }, token);
    /// <summary>Reads one bounded original snapshot before review; absence never becomes an unrestricted query.</summary>
    public Task<SavedQuerySnapshot?> QueryAsync(int employeeId, int id, CancellationToken token) => RunAsync("SearchResults.Query", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.ReadQueryAsync(employeeId, id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && (result.Id != id || result.Xml.Length is < 1 or > 262144)) throw new InvalidDataException("Invalid saved-query snapshot.");
        return result;
    }, token);
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Search result read started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Search result read deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Search result read failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Search result read ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
