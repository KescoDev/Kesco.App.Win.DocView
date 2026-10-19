using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Write port for own work-folder names; every call must recheck the authenticated owner at the data source.</summary>
public interface IFolderWriter
{
    /// <summary>Atomically renames an existing own folder and returns its stored name, or null for missing/unauthorized folders.</summary>
    /// <remarks>
    /// No rename of roots or substituted employees. Providers own their transaction and preserve hierarchy/documents.
    /// Cancellation is propagated; failure/cancellation during commit can require a fresh read to determine the outcome.
    /// Calls may overlap; no implicit retries. The caller owns/observes the Task.
    /// </remarks>
    Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string name, CancellationToken cancellationToken);
}

/// <summary>Sanitized write failure: asks for reconciliation because a lost response does not prove rollback.</summary>
public sealed class FolderWriteException(string diagnosticReference) : Exception("Не удалось подтвердить сохранение. Обновите дерево перед повтором.")
{
    /// <summary>Safe correlation reference for support; never SQL, parameters or a server message.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}

/// <summary>Own-folder rename workflow initiated by the tree's rename dialog; normalizes the legacy name before writing.</summary>
/// <remarks>
/// Runs without a UI context, with a 30-second default deadline and one atomic provider operation.
/// No retry or post-write cancellation check: a confirmed commit must be reported as success.
/// Logs identities/outcome/duration only. Presentation owns each Task and prevents duplicate submissions.
/// </remarks>
public sealed class FolderRenamer(IFolderWriter writer, ILogger<FolderRenamer> logger, TimeSpan? timeout = null)
{
    /// <summary>Rejects root/blank requests before I/O; the provider independently rechecks current ownership.</summary>
    public async Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string input, CancellationToken cancellationToken)
    {
        if (folder.FolderId is null) throw new ArgumentException("Рабочий корень нельзя переименовать.", nameof(folder));
        string name = FolderName.ForRename(input);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Folder.Rename", ["EmployeeId"] = folder.EmployeeId, ["FolderId"] = folder.FolderId.Value });
        var watch = Stopwatch.StartNew();
        string outcome = "Failed";
        logger.LogInformation("Folder rename started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await writer.RenameAsync(folder, name, linked.Token).ConfigureAwait(false);
            if (result is not null && result.Key != folder) throw new InvalidDataException("Provider returned another folder.");
            outcome = result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "CancelledReconcile"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOutReconcile"; throw new TimeoutException("Folder rename deadline exceeded; reconcile state."); }
        catch (Exception error) { logger.LogError(error,"Folder rename failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder rename ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
