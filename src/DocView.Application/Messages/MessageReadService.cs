using System.Diagnostics;
using System.Runtime.CompilerServices;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Orchestrates legacy message marking for all current employees; initiated by manual/automatic read and shared history.</summary>
/// <remarks>Each yielded receipt is already committed and must be recorded before requesting the next.
/// Earlier commits survive later cancellation/failure. Dependency failure continues other tuples, then reports an aggregate error;
/// explicit cancellation stops enumeration. No retry, WPF affinity or body logging.
/// A caller owns/enumerates the bounded selection; dependency calls have separate cancellable deadlines.</remarks>
public sealed class MessageReadService(IMessageReadStore store, ILogger<MessageReadService> logger, TimeSpan? timeout = null)
{
    /// <summary>Reads auto-read configuration without creating settings or activity rows.</summary>
    public Task<MessageReadOptions> LoadOptionsAsync(CancellationToken token) => RunAsync("Options", store.GetOptionsAsync, token);

    /// <summary>Preserves captured document order inside the current-employee loop; no-op tuples yield no history.</summary>
    public async IAsyncEnumerable<MessageReadReceipt> MarkSelectionAsync(IReadOnlyList<int> documentIds, bool read,
        [EnumeratorCancellation] CancellationToken token)
    {
        int[] ids = documentIds.ToArray();
        if (ids.Length is 0 or > 200 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid message document selection.", nameof(documentIds));
        var employees = await RunAsync("Employees", store.GetEmployeesAsync, token).ConfigureAwait(false);
        if (employees.Count > 256 || employees.Any(id => id <= 0) || employees.Distinct().Count() != employees.Count)
            throw new InvalidDataException("Invalid current employees.");
        int failures=0;
        foreach (int employee in employees)
            foreach (int document in ids)
            {
                MessageReadReceipt? receipt;
                try { receipt = await RunAsync("Mark", ct => store.MarkAsync(employee, document, read, ct), token).ConfigureAwait(false); }
                catch(Exception error) when(error is DocumentWorkException or TimeoutException)
                {
                    // Legacy DALC returns false for dependency failure and its worker continues other tuples.
                    // Preserve that scope without retrying a possibly committed tuple; report aggregate failure after yielding all successes.
                    failures++;continue;
                }
                if (receipt is null) continue;
                Validate(receipt);
                if (receipt.EmployeeId != employee || receipt.DocumentId != document || receipt.WasRead != read)
                    throw new InvalidDataException("Mismatched message receipt.");
                // Do not check cancellation after commit: the caller must observe and register this confirmed write.
                yield return receipt;
            }
        if(failures>0)throw new MessageReadBatchException(failures);
    }
    /// <summary>Undo/redo uses the original whole range; access revocation returns false and leaves the history entry available.</summary>
    public Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken token)
    { Validate(receipt); return RunAsync("Replay", ct => store.ReplayAsync(receipt, read, ct), token); }

    /// <summary>Rejects forged or corrupt tuples before history replay can reach a provider.</summary>
    public static void Validate(MessageReadReceipt receipt)
    {
        if (receipt.EmployeeId <= 0 || receipt.DocumentId <= 0 || receipt.MinMessageId <= 0 || receipt.MaxMessageId < receipt.MinMessageId)
            throw new InvalidDataException("Invalid message receipt range.");
    }
    /// <summary>Owns one deadline and safe diagnostics; confirmed writes are returned even if cancellation races their completion.</summary>
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "MessageRead." + operation, ["Provider"] = store.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Message operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut";logger.LogWarning("Message operation deadline exceeded"); throw new TimeoutException("Message operation deadline exceeded."); }
        catch (Exception error)
        {
            var types=new List<string>();for(Exception? current=error;current is not null;current=current.InnerException)types.Add(current.GetType().Name);
            logger.LogError(error,"Message operation failed: {ExceptionTypes}",string.Join(" -> ",types));throw;
        }
        finally { logger.LogInformation("Message operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
