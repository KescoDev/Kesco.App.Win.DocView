using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Read-only message use case called by the message controller; validates provider pages and owns a dependency deadline.</summary>
/// <remarks>Runs on any context, no UI affinity or writes. Caller awaits errors/cancellation; no implicit retries.
/// Logs only identities, timings and exception types, never message bodies or recipients.</remarks>
public sealed class MessageBrowser(IMessageReader reader, ILogger<MessageBrowser> logger, TimeSpan? timeout = null)
{
    private readonly TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(30);

    /// <summary>Reads one page without changing read state; distinguishes caller cancellation from a dependency deadline.</summary>
    public Task<MessagePage?> LoadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken)
        => LoadInContextAsync(new WorkDocumentContext(folder), documentId, page, cancellationToken);

    /// <summary>Reads messages in the exact shared-surface context without assuming a work folder or changing read marks.</summary>
    public async Task<MessagePage?> LoadInContextAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        using var timer = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "Messages.Read", ["DocumentId"] = documentId, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Message read started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await reader.ReadInContextAsync(context, documentId, page, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (result is not null && (result.Items.Count > page.Size || result.Items.Any(m => m.Id <= 0) ||
                result.Items.Select(m => m.Id).Distinct().Count() != result.Items.Count))
                throw new InvalidDataException("Invalid message page.");
            outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (timer.IsCancellationRequested)
        { outcome = "TimedOut"; logger.LogWarning("Message deadline exceeded"); throw new TimeoutException("Message deadline exceeded."); }
        catch (Exception error)
        {
            var types = new List<string>();
            for (Exception? current = error; current is not null; current = current.InnerException) types.Add(current.GetType().Name);
            logger.LogError(error,"Message read failed: {ExceptionTypes}", string.Join(" -> ", types)); throw;
        }
        finally { logger.LogInformation("Message read ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
