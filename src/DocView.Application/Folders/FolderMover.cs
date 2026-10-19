using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>DBMS-neutral port for atomic own-folder moves; null means the current target, rights or hierarchy rejected the request.</summary>
public interface IFolderMover
{
    /// <summary>Moves the current subtree, preserving identities, work memberships and archive data; returns the committed source row.</summary>
    /// <remarks>
    /// Provider owns connection/transaction and serializes conflicting hierarchy writes. Recheck ancestry and authorization;
    /// never treat a missing destination as root. Cancellation before commit rolls back. Do not retry uncertain commits.
    /// </remarks>
    Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken cancellationToken);
}

/// <summary>Application use case for ordinary/Ctrl folder drops and the accessible destination dialog.</summary>
/// <remarks>
/// FolderMoveViewModel owns/awaits each call on the presentation context; this service captures no UI context.
/// A 30-second default deadline bounds the provider. Confirmed commits survive late cancellation; unknown outcomes require refresh.
/// Logs identities/outcome/timing, never folder names or raw SQL. No automatic retries or schema changes.
/// </remarks>
public sealed class FolderMover(IFolderMover provider, ILogger<FolderMover> logger, TimeSpan? timeout = null)
{
    /// <summary>Validates the move's identity contract and verifies the provider receipt before publishing success.</summary>
    public async Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken cancellationToken)
    {
        if (!move.HasValidIdentities) throw new ArgumentException("Invalid folder move identities.", nameof(move));
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Folder.Move",
            ["FolderId"] = move.Source.FolderId!.Value,
            ["DestinationId"] = move.Destination.FolderId ?? 0,
            ["Kind"] = move.Kind,
            ["Provider"] = provider.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Folder move started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await provider.MoveAsync(move, linked.Token).ConfigureAwait(false);
            if (result is not null && (result.Key != move.Source || result.ParentId == result.Key.FolderId ||
                (move.Kind == FolderMoveKind.Into && result.ParentId != move.Destination.FolderId)))
                throw new InvalidDataException("Provider returned an invalid folder move receipt.");
            outcome = result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "CancelledReconcile"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOutReconcile"; throw new TimeoutException("Folder move deadline exceeded; reconcile state."); }
        catch (Exception error) { logger.LogError(error, "Folder move failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder move ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
