using DocView.Domain;
using System.Diagnostics;

namespace DocView.Application;

public sealed partial class DiskOutputWorkflow
{
    private readonly object ownerSync = new();
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;
    private bool recovering;
    private bool closing;
    private TaskCompletionSource idle = CompletedSignal();
    private Task<DiskOutputRecoveryResult>? closeTask;
    private IDiskOutputArtifactLease? retainedArtifact;
    private IDiskOutputDestinationLease? retainedDestination;

    /// <summary>Текущее состояние допуска и владения; наблюдение не выполняет ввод-вывод и скрытые повторные попытки.</summary>
    public DiskOutputOwnerState State { get { lock (ownerSync) return StateCore(); } }

    private DiskOutputOwnerState StateCore() => closing ? busy ? DiskOutputOwnerState.Closing :
        HasRetained ? DiskOutputOwnerState.ClosedQuarantined : DiskOutputOwnerState.Closed :
        busy ? recovering ? DiskOutputOwnerState.Recovering : DiskOutputOwnerState.Running :
        HasRetained ? DiskOutputOwnerState.Quarantined : DiskOutputOwnerState.Ready;
    private bool HasRetained => retainedArtifact is not null || retainedDestination is not null;

    private DiskOutputIssue EnterBatch()
    {
        lock (ownerSync)
        {
            if (closing) return DiskOutputIssue.OwnerClosed;
            if (busy) return DiskOutputIssue.Busy;
            if (HasRetained) return DiskOutputIssue.CleanupRequired;
            busy = true;
            idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return DiskOutputIssue.None;
        }
    }

    private void ExitOperation()
    {
        lock (ownerSync)
        {
            busy = false;
            recovering = false;
            idle.TrySetResult();
        }
    }

    private void RetainArtifact(IDiskOutputArtifactLease artifact) { lock (ownerSync) retainedArtifact = artifact; }
    private void RetainDestination(IDiskOutputDestinationLease destination) { lock (ownerSync) retainedDestination = destination; }
    private DiskOutputIssue CancellationIssue(CancellationToken caller) =>
        caller.IsCancellationRequested || lifetime.IsCancellationRequested ? DiskOutputIssue.Cancelled : DiskOutputIssue.TimedOut;

    /// <summary>Повторяет только незавершённое идемпотентное освобождение, но не получение, публикацию и откат.</summary>
    /// <remarks>Admits at most one recovery. Tokens are independent finite cleanup deadlines, not old caller
    /// cancellation. Success permits a new batch only when the owner has not closed. Failures retain the same
    /// bounded leases and may be explicitly retried; creating another owner must not discard this quarantine.</remarks>
    public Task<DiskOutputRecoveryResult> RecoverCleanupAsync() => RecoverCoreAsync(false);

    private async Task<DiskOutputRecoveryResult> RecoverCoreAsync(bool closeOwner)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, lastOperationId);
        var watch = Stopwatch.StartNew();
        IDiskOutputArtifactLease? artifact;
        IDiskOutputDestinationLease? destination;
        lock (ownerSync)
        {
            if (busy || (closing && !closeOwner && closeTask is { IsCompleted: false }))
                return new(StateCore(), DiskOutputCleanupStatus.NotRequired, DiskOutputIssue.Busy);
            if (!HasRetained) return new(StateCore(), DiskOutputCleanupStatus.NotRequired, DiskOutputIssue.None);
            busy = recovering = true;
            idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
            artifact = retainedArtifact;
            destination = retainedDestination;
        }
        var cleanup = DiskOutputCleanupStatus.NotRequired;
        try
        {
            if (destination is not null)
            {
                cleanup = await ReleaseAsync(destination.ReleaseAsync, destination.Preparation.Item.ReviewedFacts.ItemId,
                    DiskOutputDiagnosticStep.DestinationCleanup).ConfigureAwait(false);
                if (cleanup == DiskOutputCleanupStatus.Released) { lock (ownerSync) retainedDestination = null; }
            }
            if (artifact is not null)
            {
                var released = await ReleaseAsync(artifact.ReleaseAsync, artifact.Preparation.Item.ReviewedFacts.ItemId,
                    DiskOutputDiagnosticStep.SourceCleanup).ConfigureAwait(false);
                if (released == DiskOutputCleanupStatus.Released) { lock (ownerSync) retainedArtifact = null; }
                cleanup = CombineCleanup(cleanup, released);
            }
        }
        finally { ExitOperation(); }
        DiskOutputRecoveryResult result;
        lock (ownerSync) result = new(StateCore(), cleanup, HasRetained ? DiskOutputIssue.CleanupRequired : DiskOutputIssue.None);
        try { DiskOutputDiagnosticEvents.Recovered(logger, lastOperationId, result.State, result.Issue, watch.ElapsedMilliseconds); } catch { }
        return result;
    }

    /// <summary>Закрывает допуск, отменяет и дожидается текущей принадлежащей работы, затем однократно пытается выполнить сохранённую очистку.</summary>
    /// <remarks>Concurrent close calls share one task. ClosedQuarantined remains recoverable; this method never
    /// deletes a confirmed output or forgets an unreleased source. Native-port cooperation is required to drain.</remarks>
    public Task<DiskOutputRecoveryResult> CloseAsync()
    {
        TaskCompletionSource<DiskOutputRecoveryResult> completion;
        Task current;
        lock (ownerSync)
        {
            if (closeTask is not null) return closeTask;
            closing = true;
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            closeTask = completion.Task;
            current = idle.Task;
        }
        // Обработчики отмены и очистка не выполняются под ownerSync. Этой асинхронной работой владеет задача закрытия.
        _ = CompleteCloseAsync(current, completion);
        return completion.Task;
    }

    private async Task CompleteCloseAsync(Task current, TaskCompletionSource<DiskOutputRecoveryResult> completion)
    {
        try
        {
            var cancellationFault = false;
            try { await lifetime.CancelAsync().ConfigureAwait(false); }
            catch (Exception) { cancellationFault = true; }
            await current.ConfigureAwait(false);
            var result = await RecoverCoreAsync(true).ConfigureAwait(false);
            completion.TrySetResult(cancellationFault && result.Issue == DiskOutputIssue.None ?
                result with { Issue = DiskOutputIssue.ProtocolViolation } : result);
        }
        catch (Exception error) { completion.TrySetException(error); }
    }

    /// <summary>Дожидается закрытия; незавершённая очистка вызывает безопасное исключение и остаётся доступной для явного восстановления.</summary>
    public async ValueTask DisposeAsync()
    {
        var result = await CloseAsync().ConfigureAwait(false);
        if (result.Issue != DiskOutputIssue.None && State != DiskOutputOwnerState.Closed)
            throw new InvalidOperationException("Disk output owner requires explicit cleanup recovery.");
        lifetime.Dispose();
    }

    private static TaskCompletionSource CompletedSignal()
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.SetResult();
        return signal;
    }
}
