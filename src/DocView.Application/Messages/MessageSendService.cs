using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Observed terminal state of one captured send attempt; non-completed attempts must not be resubmitted automatically.</summary>
public enum MessageSendStatus
{
    /// <summary>Every message dispatch and any requested work removal was confirmed.</summary>
    Completed,
    /// <summary>Current access or a required target was lost; earlier confirmed messages remain committed.</summary>
    Unavailable,
    /// <summary>Dependency failure; the current write may have an unknown outcome.</summary>
    Failed,
    /// <summary>Caller cancelled; confirmed earlier receipts remain available for reconciliation.</summary>
    Cancelled,
    /// <summary>One dependency exceeded its deadline; no retry or subsequent removal follows.</summary>
    TimedOut
}

/// <summary>Partial/complete result retaining all known committed identities, never message bodies.</summary>
/// <remarks>Prepared.Count can exceed Dispatched when dispatch failed after message commit.
/// WorkRemoval is present only for confirmed removal; null does not prove rollback after an uncertain failure.</remarks>
public sealed record MessageSendResult(MessageSendStatus Status, IReadOnlyList<MessageQueuedReceipt> Prepared,
    int Dispatched, WorkBatchReceipt? WorkRemoval, Guid OperationId);

/// <summary>Application use case for Send and SendAndDel; validates effective messages before any side effect.</summary>
/// <remarks>Called by the queued MessageSendViewModel; SqlMessageSendStore and the explicit simulator implement the port.
/// The caller serializes attempts and owns the returned task.
/// No UI context, automatic retry or timers. Messages execute sequentially, personal before common;
/// first failure stops further sends and removal. Each dependency has a cancellable deadline.
/// Queue commits survive later dispatch failure/cancellation, matching legacy transaction boundaries.
/// Removing from a root means all captured employee placements; another folder removes only that folder.</remarks>
public sealed class MessageSendService(IMessageSendStore store, WorkBatchService work,
    ILogger<MessageSendService> logger, TimeSpan? timeout = null)
{
    /// <summary>Captures/validates the draft synchronously; an empty normalized plan cannot reach Prepare, Dispatch or work removal.</summary>
    public Task<MessageSendResult> SendAsync(WorkFolderKey source, IReadOnlyList<int> documents, string commonText,
        IReadOnlyList<MessageRecipientDraft> recipients, bool removeWork, CancellationToken token)
    {
        var plan = MessageSendPlan.Create(documents, commonText, recipients);
        return ExecuteAsync(source, plan, removeWork, token);
    }

    /// <summary>Source-neutral captured send; non-Work origins cannot enter work removal.</summary>
    public Task<MessageSendResult> SendAsync(CapturedMessageDocumentSelection capture, string commonText,
        IReadOnlyList<MessageRecipientDraft> recipients, bool removeWork, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (removeWork && capture.RemovalSource is null) throw new ArgumentException("Work removal is unavailable for this captured source.");
        return ExecuteAsync(capture.RemovalSource, MessageSendPlan.Create(capture.DocumentIds, commonText, recipients), removeWork, token, capture.ActorId);
    }
    /// <summary>Observes each commit before starting the next cancellable stage; removal is reachable only after all dispatch confirmations.</summary>
    private async Task<MessageSendResult> ExecuteAsync(WorkFolderKey? source, MessageSendPlan plan, bool removeWork, CancellationToken token, int actorId = 0)
    {
        var operationId = Guid.NewGuid(); var watch = Stopwatch.StartNew(); List<MessageQueuedReceipt> prepared = []; int dispatched = 0;
        WorkBatchReceipt? removal = null; var status = MessageSendStatus.Failed;
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = operationId, ["Operation"] = "MessageSend", ["Provider"] = store.GetType().Name, ["DocumentCount"] = plan.DocumentIds.Count, ["MessageCount"] = plan.Messages.Count });
        logger.LogInformation("Message send started");
        try
        {
            foreach (var message in plan.Messages)
            {
                var receipt = await RunAsync(ct => store.PrepareAsync(message with { ActorId = actorId }, ct), token).ConfigureAwait(false);
                if (receipt is null) { status = MessageSendStatus.Unavailable; return Result(); }
                if (receipt.MessageId <= 0 || receipt.DocumentId != message.DocumentId) throw new InvalidDataException("Invalid queued message receipt.");
                prepared.Add(receipt);
                if (!await RunAsync(ct => store.DispatchAsync(receipt, ct), token).ConfigureAwait(false))
                { status = MessageSendStatus.Unavailable; return Result(); }
                dispatched++;
            }
            if (removeWork)
            {
                token.ThrowIfCancellationRequested();
                if (source is null) throw new InvalidDataException("Captured removal source missing.");
                removal = await work.ApplyAsync(new(source.EmployeeId, plan.DocumentIds,
                    source.FolderId is null ? [] : [new(source, false)], source.FolderId is null), token).ConfigureAwait(false);
                if (removal is null) { status = MessageSendStatus.Unavailable; return Result(); }
            }
            status = MessageSendStatus.Completed; return Result();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { status = MessageSendStatus.Cancelled; return Result(); }
        catch (TimeoutException) { status = MessageSendStatus.TimedOut; return Result(); }
        catch (Exception error) when (error is MessageSendException or DocumentWorkException or InvalidDataException)
        { logger.LogError(error, "Message send failed: {ExceptionType}", error.GetType().Name); status = MessageSendStatus.Failed; return Result(); }
        finally { logger.LogInformation("Message send ended: {Status}; prepared {Prepared}; dispatched {Dispatched}; elapsed {ElapsedMs} ms", status, prepared.Count, dispatched, watch.ElapsedMilliseconds); }
        MessageSendResult Result() => new(status, prepared.AsReadOnly(), dispatched, removal, operationId);
    }

    /// <summary>Owns one I/O deadline; preserves confirmed receipts even if cancellation arrives after completion.</summary>
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { linked.Token.ThrowIfCancellationRequested(); return await action(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new TimeoutException("Message send deadline exceeded."); }
    }
}
