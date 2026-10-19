using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Provider contract for the shared subtree, independent document rights and scoped membership writes.</summary>
/// <remarks>Every method rechecks the actual principal. Original writes can retain a partial prefix; they preserve
/// archive data and return observed post-trigger changes only on complete success. Caller owns Task;
/// implementations honor cancellation and never retry an unknown commit or bypass a writable view.</remarks>
public interface ISharedFolderStore
{
    /// <summary>Returns at most 10000 deduplicated folders with effective inherited access; no owner roots.</summary>
    Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token);
    /// <summary>Returns a bounded page, or null when this captured shared folder is no longer authorized.</summary>
    Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token);
    /// <summary>Returns metadata only while grant, membership and independent document rights all remain valid.</summary>
    Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token);
    /// <summary>Changes only captured-folder memberships under current FullAccess; null denies the entire action.</summary>
    Task<WorkBatchReceipt?> ChangeMembershipsAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token);
}

/// <summary>Actual-owner direct grant port. Shared/substitute capability is insufficient for grant management.</summary>
public interface ISharedGrantStore
{
    /// <summary>Returns direct grants only to the actual owner, or null for an unavailable folder/principal.</summary>
    Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token);
    /// <summary>Preflights a captured set, performs original individual commands and returns a verified complete owner snapshot.</summary>
    /// <remarks>Preflight does not promise atomic authorization. Later faults can retain a confirmed prefix;
    /// implementations report it safely and never retry or claim whole-set rollback.</remarks>
    Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token);
}

/// <summary>Sanitized shared-access dependency failure; presentation reconciles uncertain writes without retry.</summary>
public sealed class SharedFolderException(string reference, bool mayHaveCommitted = false, int confirmedCount = 0)
    : Exception("Не удалось выполнить операцию общего доступа. Обновите данные.")
{
    /// <summary>Opaque correlation for safe diagnostics, never SQL, credentials or employee captions.</summary>
    public string DiagnosticReference { get; } = reference;
    /// <summary>Original individual dispatch may already have effects; cancellation does not prove rollback.</summary>
    public bool MayHaveCommitted { get; } = mayHaveCommitted;
    /// <summary>Number of independently verified original commands in the captured input prefix; no employee payload.</summary>
    public int ConfirmedCount { get; } = confirmedCount is >= 0 and <= 100 ? confirmedCount : throw new ArgumentOutOfRangeException(nameof(confirmedCount));
}

/// <summary>Database-neutral B05.04 browsing, owner grants and shared-folder-only writes, called by MVVM controllers.</summary>
/// <remarks>No UI context is required. One finite deadline per call; cancellation propagates to the provider.
/// Read results reject late cancellation, confirmed writes survive it. No implicit retries. Presentation owns
/// operation ordering and tasks; the provider owns connections/transactions and current authorization.</remarks>
public sealed class SharedFolderService(ISharedFolderStore folders, ISharedGrantStore grants,
    ILogger<SharedFolderService> logger, TimeSpan? timeout = null)
{
    /// <summary>Reads and validates the bounded inherited tree without creating unauthorized missing parents.</summary>
    public Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token) => RunAsync("Folders", async ct =>
    {
        var rows = (await folders.ReadFoldersAsync(ct).ConfigureAwait(false)).ToArray(); ct.ThrowIfCancellationRequested();
        if (rows.Length > 10000 || rows.Select(x => x.Key).Distinct().Count() != rows.Length || rows.Any(x => !Enum.IsDefined(x.Access))) throw new InvalidDataException("Invalid shared navigation.");
        var byKey = rows.ToDictionary(x => x.Key); var complete = new HashSet<SharedFolderKey>();
        foreach (var row in rows)
        {
            var path = new HashSet<SharedFolderKey>(); var current = row;
            while (!complete.Contains(current.Key))
            {
                if (!path.Add(current.Key)) throw new InvalidDataException("Shared hierarchy cycle.");
                if (current.ParentId is not { } parent) break;
                if (!byKey.TryGetValue(new(current.Key.OwnerId, parent), out current!)) throw new InvalidDataException("Missing shared parent.");
            }
            complete.UnionWith(path);
        }
        return (IReadOnlyList<SharedFolder>)Array.AsReadOnly(rows);
    }, token);

    /// <summary>Loads one page only; no implicit whole-folder materialization or message marking.</summary>
    public Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token) => RunAsync("Documents", async ct =>
    {
        var result = await folders.ReadDocumentsAsync(folder, page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && (result.Items.Count > page.Size || result.Items.Any(x => x.WorkItemId <= 0 || x.DocumentId <= 0) || result.Items.Select(x => x.WorkItemId).Distinct().Count() != result.Items.Count)) throw new InvalidDataException("Invalid shared page.");
        return result;
    }, token);

    /// <summary>Reads a currently visible metadata card before launching independently guarded media/messages.</summary>
    public Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return RunAsync("Card", async ct => { var row = await folders.ReadDocumentAsync(folder, documentId, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); if (row is not null && row.DocumentId != documentId) throw new InvalidDataException("Wrong shared card."); return row; }, token);
    }

    /// <summary>Changes at most 100 memberships through original independent commands; uncertain effects require reconciliation.</summary>
    public Task<WorkBatchReceipt?> ChangeAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
    {
        var captured = changes.ToArray();
        if (captured.Length is < 1 or > 100 || captured.Any(x => x.DocumentId <= 0 || x.Folder != folder.Membership) || captured.Select(x => x.DocumentId).Distinct().Count() != captured.Length) throw new ArgumentException("Invalid shared membership scope.", nameof(changes));
        return RunAsync("Membership", async ct =>
        {
            var receipt = await folders.ChangeMembershipsAsync(folder, captured, ct).ConfigureAwait(false);
            if (receipt is not null && (receipt.ReadDocuments != 0 || receipt.Added != receipt.Changes.Count(x => x.Present) || receipt.Removed != receipt.Changes.Count(x => !x.Present) || receipt.Changes.Count > captured.Length ||
                receipt.Changes.Any(x => !captured.Contains(x)) || receipt.Changes.Select(x => x.DocumentId).Distinct().Count() != receipt.Changes.Count)) throw new InvalidDataException("Invalid shared write receipt.");
            return receipt;
        }, token);
    }

    /// <summary>Reads direct client grants only for actual-owner non-root management.</summary>
    public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token)
    {
        NonRoot(folder); return RunAsync("Grants", async ct => { var result = await grants.ReadGrantsAsync(folder, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); if (result is not null) ValidateGrants(folder, result); return result; }, token);
    }

    /// <summary>Applies captured immediate individual grants, preserving draft and partial evidence after failure/cancellation.</summary>
    public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token)
    {
        NonRoot(folder); var captured = edits.ToArray();
        if (captured.Length is < 1 or > 100 || captured.Select(x => x.RecipientId).Distinct().Count() != captured.Length || captured.Any(x => x.RecipientId <= 0 || x.Access is { } a && !Enum.IsDefined(a) || x.Original is null && x.Access is null || x.Original is { } o && (o.Folder != folder || o.RecipientId != x.RecipientId))) throw new ArgumentException("Invalid grant edits.", nameof(edits));
        foreach (var original in captured.Where(x => x.Original is not null)) ValidateGrants(folder, [original.Original!]);
        return RunAsync("EditGrants", async ct =>
        {
            var result = await grants.EditGrantsAsync(folder, captured, ct).ConfigureAwait(false);
            if (!Enum.IsDefined(result.Outcome)) throw new InvalidDataException("Invalid grant outcome."); ValidateGrants(folder, result.Grants);
            if (result.Outcome is SharedGrantOutcome.Completed or SharedGrantOutcome.Unchanged)
                foreach (var edit in captured) { var row = result.Grants.SingleOrDefault(x => x.RecipientId == edit.RecipientId); if (edit.Access is null ? row is not null : row?.Access != edit.Access) throw new InvalidDataException("Unconfirmed grant intent."); }
            return result;
        }, token);
    }

    private static void NonRoot(WorkFolderKey folder) { if (folder.FolderId is null) throw new ArgumentException("Cannot share a root.", nameof(folder)); }
    private static void ValidateGrants(WorkFolderKey folder, IReadOnlyList<SharedFolderGrant> rows)
    { if (rows.Count > 10000 || rows.Any(x => x.Id <= 0 || x.RecipientId <= 0 || x.Folder != folder || !Enum.IsDefined(x.Access)) || rows.Select(x => x.Id).Distinct().Count() != rows.Count || rows.Select(x => x.RecipientId).Distinct().Count() != rows.Count) throw new InvalidDataException("Invalid grant snapshot."); }
    /// <summary>Owns the deadline and observes only safe exception types; provider internals never enter operational logs.</summary>
    private async Task<T> RunAsync<T>(string action, Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(30)); using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "SharedFolder." + action, ["Provider"] = folders.GetType().Name });
        logger.LogInformation("Shared folder operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await operation(linked.Token).ConfigureAwait(false); logger.LogInformation("Shared folder operation completed"); return result; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { logger.LogWarning("Shared folder dependency deadline exceeded"); throw new TimeoutException("Превышено время операции общего доступа."); }
        catch (OperationCanceledException) { logger.LogInformation("Shared folder operation cancelled"); throw; }
        catch (Exception error) { logger.LogError(error, "Shared folder operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Shared folder operation ended; elapsed {ElapsedMs} ms", watch.ElapsedMilliseconds); }
    }
}
