using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>DB-neutral authorized single-document lookup, placement read and idempotent authorized-folder insertion.</summary>
public interface IDocumentWorkStore
{
    /// <summary>Returns the current employee's placements or null for absent/inaccessible documents or a forged employee.</summary>
    Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken cancellationToken);
    /// <summary>Adds one membership atomically; rechecks current identity/document/folder and serializes duplicate inserts. Null means unavailable.</summary>
    /// <remarks>Provider owns connection/transaction. Preserve existing memberships, archive data and trigger effects; no implicit retry.</remarks>
    Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken cancellationToken);
}

/// <summary>Safe provider error for work placements; raw SQL, driver messages and connection data never cross this boundary.</summary>
public sealed class DocumentWorkException(string diagnosticReference) : Exception("Не удалось выполнить операцию с документом. Обновите данные.")
{
    /// <summary>Opaque reference to structured diagnostics, suitable for the UI.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}

/// <summary>Use cases behind DocumentWorkViewModel: ID lookup, read-only placements and adding one document to the captured employee's authorized work.</summary>
/// <remarks>
/// Caller owns/awaits tasks. No UI context; cancellation/deadline propagate to the provider, default 30 seconds.
/// Reads reject late cancellation; committed writes survive it. No automatic retry after an uncertain response.
/// Logs non-sensitive IDs, outcome and duration; no document names/content. Authorizations are rechecked by the provider.
/// </remarks>
public sealed class DocumentWorkService(IDocumentWorkStore store, ILogger<DocumentWorkService> logger, TimeSpan? timeout = null)
{
    /// <summary>Reads an authorized document independently of whether it already has a work membership.</summary>
    public Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        return RunAsync("DocumentWork.Read", documentId, async cancellation =>
        {
            var state = await store.ReadAsync(documentId, employeeId, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if (state is not null && (state.DocumentId != documentId || state.EmployeeId != employeeId || state.Placements.Count > 10000 ||
                state.Placements.Any(x => x.WorkItemId <= 0 || x.Folder.EmployeeId != employeeId) ||
                state.Placements.Select(x => x.WorkItemId).Distinct().Count() != state.Placements.Count ||
                state.Placements.Select(x => x.Folder).Distinct().Count() != state.Placements.Count))
                throw new InvalidDataException("Invalid document placement snapshot.");
            return state;
        }, token);
    }
    /// <summary>Adds one membership and verifies its committed identity; duplicate membership insertion is a no-op.</summary>
    public Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return RunAsync("DocumentWork.Add", documentId, async cancellation =>
        {
            var receipt = await store.AddAsync(documentId, destination, cancellation).ConfigureAwait(false);
            if (receipt is not null && (receipt.DocumentId != documentId || receipt.Placement.Folder != destination || receipt.Placement.WorkItemId <= 0))
                throw new InvalidDataException("Invalid committed work placement.");
            return receipt;
        }, token);
    }
    /// <summary>Owns one deadline and observes failures without logging private provider messages.</summary>
    private async Task<T> RunAsync<T>(string operation, int documentId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentId"] = documentId,
            ["Provider"] = store.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Document work operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Document work deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Document work failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Document work ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
