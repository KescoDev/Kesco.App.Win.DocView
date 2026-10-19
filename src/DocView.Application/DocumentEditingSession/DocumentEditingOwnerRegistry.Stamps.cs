using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // The registry gate protects image reservation identity and uncertainty quarantine against openings/retirement.
    private readonly Dictionary<int, TaskCompletionSource> stampReservations = [];
    private readonly Dictionary<int, DocumentSignatureScope> uncertainStamps = [];

    /// <summary>Резервирует изображение до проверки существования владельца; очередь существующего владельца удерживает фактическую запись.</summary>
    /// <remarks>At most eight active/unresolved operations. Unpublished opening gets a waiter until this task drains.
    /// No provider await holds the registry gate. Shutdown observes all reservation completions before owner retirement.</remarks>
    internal async Task<DocumentStampCommitResult> CommitStampAsync(DocumentStampWriteRequest request,
        DocumentStampCommitService executor, CancellationToken token)
    {
        var scope = request.Baseline.Scope; int imageId = scope.ImageId!.Value;
        Entry? entry = null; TaskCompletionSource completion;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (uncertainStamps.ContainsKey(imageId)) return new(DocumentStampCommitOutcome.Unknown);
            if (disposed || Volatile.Read(ref closing) != 0 || stampReservations.ContainsKey(imageId) || savePreparations.ContainsKey(imageId) || archiveMutationReservations.ContainsKey(imageId) ||
                stampReservations.Count + uncertainStamps.Count >= MaximumOwners)
                return new(DocumentStampCommitOutcome.Busy);
            if (owners.TryGetValue(imageId, out entry))
            {
                if (entry.Key.Origin != scope.Origin || entry.Key.Image.DocumentId != scope.DocumentId)
                    return new(DocumentStampCommitOutcome.Conflict);
                if (entry.Retiring is not null || entry.Waiters >= 16) return new(DocumentStampCommitOutcome.Busy);
                entry.Waiters++;
            }
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); stampReservations.Add(imageId, completion);
        }
        finally { gate.Release(); }
        var result = new DocumentStampCommitResult(DocumentStampCommitOutcome.Failed);
        try
        {
            var opened = entry is null ? null : await entry.Opening!.WaitAsync(token).ConfigureAwait(false);
            if (opened?.Session is { } session)
            {
                var queued = await session.ExecuteAsync(new CommitEditingStamp(request, executor), token).ConfigureAwait(false);
                result = queued.StampCommit ?? new(queued.Outcome switch
                {
                    EditingRequestOutcome.Busy => DocumentStampCommitOutcome.Busy,
                    EditingRequestOutcome.Cancelled or EditingRequestOutcome.TimedOut => DocumentStampCommitOutcome.Cancelled,
                    EditingRequestOutcome.DraftDecisionRequired => DocumentStampCommitOutcome.DraftDecisionRequired,
                    EditingRequestOutcome.Unavailable or EditingRequestOutcome.StateChanged or EditingRequestOutcome.Closed => DocumentStampCommitOutcome.Conflict,
                    _ => DocumentStampCommitOutcome.Failed
                });
            }
            else
            {
                // Открытие подписанного документа только для чтения не имеет черновика. Процесс штампа проверяет собственную возможность, а не разрешение физической правки.
                result = await executor.WriteReservedAsync(request, token).ConfigureAwait(false);
            }
            return result;
        }
        finally
        {
            // Очистка не подменяет подтверждённый результат; резервирование сохраняется до завершения операций неопубликованного источника.
            if (entry is not null)
            {
                try { await ReleaseWaiterAsync(entry).ConfigureAwait(false); }
                catch (Exception error) { try { logger.LogWarning("Stamp owner release failed with {ExceptionType}", error.GetType().Name); } catch { } }
            }
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (result.Outcome == DocumentStampCommitOutcome.Unknown) uncertainStamps[imageId] = scope;
                stampReservations.Remove(imageId);
            }
            finally { gate.Release(); completion.TrySetResult(); }
        }
    }

    /// <summary>Снимает только барьер неопределённости точного источника после проверки новой явной сверки общедоступной службой.</summary>
    internal async Task<bool> AcknowledgeStampReviewAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        if (scope.ImageId is not > 0) return false;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || stampReservations.ContainsKey(scope.ImageId.Value) ||
                uncertainStamps.GetValueOrDefault(scope.ImageId.Value) != scope) return false;
            uncertainStamps.Remove(scope.ImageId.Value); return true;
        }
        finally { gate.Release(); }
    }
}
