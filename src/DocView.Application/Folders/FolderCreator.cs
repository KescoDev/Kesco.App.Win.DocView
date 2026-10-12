using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Creates work folders under a root or folder owned by the authenticated employee.</summary>
public interface IFolderCreator
{
    /// <summary>Creates one empty last child and returns its stored identity/name, or null if the parent/owner is no longer available.</summary>
    /// <remarks>
    /// The provider rechecks identity and parent inside its write transaction, owns all resources and preserves existing hierarchy rules.
    /// Calls may overlap; the provider serializes conflicting hierarchy mutations. Cancellation before commit rolls back;
    /// an interrupted commit can require reconciliation. No automatic retries or guessing a missing parent as the root.
    /// </remarks>
    Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string name, CancellationToken cancellationToken);
}

/// <summary>Application use case for the work-tree's New Folder command; validates names and observes a single atomic provider write.</summary>
/// <remarks>
/// Any context may call it; no WPF dispatcher is captured. Caller owns/awaits the Task. Deadline defaults to 30 seconds.
/// Does not create documents, subscriptions or read marks. Confirmed commits survive late cancellation; errors never trigger a retry.
/// Logs correlation, parent identity, provider, outcome and elapsed time without user-supplied names.
/// </remarks>
public sealed class FolderCreator(IFolderCreator provider, ILogger<FolderCreator> logger, TimeSpan? timeout = null)
{
    /// <summary>Normalizes/validates the requested name, creates under the captured parent and verifies returned ownership.</summary>
    public async Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string input, CancellationToken cancellationToken)
    {
        string name = FolderName.ForCreation(input);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Folder.Create", ["EmployeeId"] = parent.EmployeeId, ["ParentFolderId"] = parent.FolderId ?? 0,
            ["Provider"] = provider.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Folder creation started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await provider.CreateAsync(parent, name, linked.Token).ConfigureAwait(false);
            if (result is not null && (result.Key.EmployeeId != parent.EmployeeId || result.Key.FolderId is null ||
                result.Key == parent || result.ParentId != parent.FolderId))
                throw new InvalidDataException("Provider returned an invalid created folder.");
            outcome = result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "CancelledReconcile"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOutReconcile"; throw new TimeoutException("Folder creation deadline exceeded; reconcile state."); }
        catch (Exception error) { logger.LogError(error,"Folder creation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder creation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
