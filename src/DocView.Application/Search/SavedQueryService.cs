using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Current-operator saved-query persistence port with original independent save/rename/delete commands.</summary>
public interface ISavedQueryStore
{
    /// <summary>Reads names only, ordered by name/ID, with a bounded look-ahead row.</summary>
    Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token);
    /// <summary>Reads original bounded XML for one authorized query; null means inaccessible/missing.</summary>
    Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token);
    /// <summary>Preserves original save/rename column sets and conflict order; partial effects require reconciliation, never retries.</summary>
    Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token);
    /// <summary>Deletes only an unchanged authorized snapshot; never deletes documents or found results.</summary>
    Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token);
}

/// <summary>Safe saved-query persistence failure without SQL, names, XML or connection details.</summary>
public sealed class SavedQueryException(Guid operationId, bool commitOutcomeUnknown,
    SavedQueryConfirmedSteps confirmedSteps = SavedQueryConfirmedSteps.None, int? confirmedSourceId = null)
    : Exception("Не удалось выполнить операцию с сохранённым запросом. Обновите список перед повтором.")
{
    /// <summary>Correlation with DataAccess diagnostics.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>A failed response may follow a committed write; read reconciliation is required.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
    /// <summary>Earlier separately completed commands; later failure does not roll them back.</summary>
    public SavedQueryConfirmedSteps ConfirmedSteps { get; } = confirmedSteps;
    /// <summary>Actual source ID only after observed original save/rename completion; never a guessed new identity.</summary>
    public int? ConfirmedSourceId { get; } = confirmedSourceId;
}

/// <summary>Cancelled native saved-query operation retaining earlier effects and possible dispatch uncertainty.</summary>
/// <remarks>No names/XML/provider messages. The caller must refresh instead of retrying or claiming rollback.</remarks>
public sealed class SavedQueryCanceledException(Guid operationId, bool outcomeUnknown, SavedQueryConfirmedSteps confirmedSteps,
    int? confirmedSourceId, CancellationToken token) : OperationCanceledException("Saved-query operation was cancelled; refresh required.", token)
{
    /// <summary>Safe correlation for the cancelled operation.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>A dispatched independent mutation may have completed.</summary>
    public bool OutcomeUnknown { get; } = outcomeUnknown;
    /// <summary>Confirmed earlier mutations survive cancellation of the later step.</summary>
    public SavedQueryConfirmedSteps ConfirmedSteps { get; } = confirmedSteps;
    /// <summary>Actual observed source ID, if the source command completed before cancellation.</summary>
    public int? ConfirmedSourceId { get; } = confirmedSourceId;
}

/// <summary>B08 save/load/rename/delete workflows; UI owns serialization and explicit overwrite confirmation.</summary>
/// <remarks>Captures no WPF context. One active call and sixteen waiting share a 30-second queue/dependency deadline, propagated cancellation
/// and safe timing logs. The caller awaits tasks and reconciles after uncertain writes. Raw source XML is retained.</remarks>
public sealed class SavedQueryService(ISavedQueryStore store, ILegacySearchXmlAdapter adapter, ILogger<SavedQueryService> logger)
{
    // Serializes this session's saved-query commands in bounded async ownership, replacing client employee-row locks.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;
    /// <summary>Reads lazy names; rejects oversized/duplicate pages before publishing them to a UI.</summary>
    public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => Run("SavedQuery.List", async ct =>
    {
        var result = await store.ListAsync(page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0 || x.Name.Length > 300) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid saved-query page.");
        return result;
    }, token);
    /// <summary>Fetches a selected query's original XML without repairing or automatically executing it.</summary>
    public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        return Run("SavedQuery.Read", async ct =>
        {
            var result = await store.ReadAsync(id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
            if (result is not null && (result.Id != id || result.Xml.Length > 262144 || result.Name.Length > 300))
                throw new InvalidDataException("Saved query exceeds supported editor capacity.");
            return result;
        }, token);
    }
    /// <summary>Validates the bounded XML envelope off the UI thread; reviewable criterion errors do not prevent preserving the query.</summary>
    public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) => Run("SavedQuery.Save", async ct =>
    {
        if (!request.RenameOnly)
        {
            var normalized = await Task.Run(() => adapter.Normalize(request.Xml), ct).ConfigureAwait(false);
            if (!normalized.ParsedOptions) throw new ArgumentException("XML запроса невалиден: исправьте его структуру перед сохранением.");
        }
        return ValidateReceipt(await store.SaveAsync(request, ct).ConfigureAwait(false));
    }, token);
    /// <summary>Deletes the explicitly confirmed captured snapshot without retrying or touching its former results.</summary>
    public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.Id <= 0 || expected.Xml.Length > 262144) throw new ArgumentException("Invalid saved query.");
        return Run("SavedQuery.Delete", async ct => ValidateReceipt(await store.DeleteAsync(expected, ct).ConfigureAwait(false)), token);
    }
    /// <summary>Rejects malformed provider receipts before accepting a committed identity or overwrite snapshot.</summary>
    private static SavedQueryReceipt ValidateReceipt(SavedQueryReceipt receipt)
    {
        if (!Enum.IsDefined(receipt.Outcome) || receipt.Outcome == SavedQueryOutcome.Completed && receipt.Id is not > 0 ||
            receipt.Outcome == SavedQueryOutcome.NameConflict && receipt.Conflict is null ||
            receipt.Outcome != SavedQueryOutcome.NameConflict && receipt.Conflict is not null)
            throw new InvalidDataException("Invalid saved-query receipt.");
        if (receipt.Conflict is { } conflict) _ = new SavedQueryWrite(conflict.Name, conflict.Xml, conflict);
        return receipt;
    }
    /// <summary>Owns the deadline and observes failures/cancellation, logging only operation identity/type and duration.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new SavedQueryException(Guid.NewGuid(), false); }
        bool entered = false;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        IDisposable? scope = null; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try
        {
            try { scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name }); } catch { }
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            try { logger.LogInformation("Saved-query operation started"); } catch { }
            var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (SavedQueryCanceledException error) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new SavedQueryException(error.OperationId, error.OutcomeUnknown, error.ConfirmedSteps, error.ConfirmedSourceId); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Saved-query deadline exceeded."); }
        catch (Exception error) { try { logger.LogError(error, "Saved-query operation failed: {ExceptionType}", error.GetType().Name); } catch { } throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { logger.LogInformation("Saved-query operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); } catch { }
            try { scope?.Dispose(); } catch { }
        }
    }
}
