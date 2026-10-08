using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // Shares existing preparation reservations so close/stamp/mutation cannot retire the source mid-transfer.
    internal async Task<IEditingArtifactLease> PrepareDownloadAsync(EditingDownloadPreparation preparation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(preparation);
        var source = preparation.Source;
        int imageId = source.Baseline.Image.ImageId; Entry entry; TaskCompletionSource completion;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || savePreparations.ContainsKey(imageId) ||
                stampReservations.ContainsKey(imageId) || uncertainStamps.ContainsKey(imageId) || archiveMutationReservations.ContainsKey(imageId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (!owners.TryGetValue(imageId, out entry!) || !entry.Published || entry.Key.Origin != source.Baseline.Origin ||
                entry.Key.Image != source.Baseline.Image)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (entry.Retiring is not null || entry.Waiters >= 16) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            savePreparations.Add(imageId, completion); entry.Waiters++;
        }
        finally { gate.Release(); }
        try
        {
            var opened = await entry.Opening!.WaitAsync(token).ConfigureAwait(false);
            var session = opened.Session;
            if (session is null || session.DraftId != source.DraftId) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var result = await session.ExecuteAsync(new PrepareEditingDownload(preparation), token).ConfigureAwait(false);
            if (result.DownloadPrepared is { } output && result.Outcome == EditingRequestOutcome.Unchanged) return output;
            throw new DocumentSaveOperationException(result.SaveIssue ?? result.Outcome switch
            {
                EditingRequestOutcome.Busy => DocumentSaveIssue.Busy,
                EditingRequestOutcome.Cancelled => DocumentSaveIssue.Cancelled,
                EditingRequestOutcome.TimedOut => DocumentSaveIssue.TimedOut,
                EditingRequestOutcome.Unavailable or EditingRequestOutcome.StateChanged or EditingRequestOutcome.Closed => DocumentSaveIssue.Conflict,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }
        finally
        {
            try { await ReleaseWaiterAsync(entry).ConfigureAwait(false); }
            finally
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try { savePreparations.Remove(imageId); }
                finally { gate.Release(); completion.TrySetResult(); }
            }
        }
    }
}
