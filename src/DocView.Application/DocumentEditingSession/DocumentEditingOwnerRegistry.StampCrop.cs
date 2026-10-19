using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    /// <summary>Читает только уже опубликованный точный черновик; резервирование и очередь исключают гонки закрытия и версии.</summary>
    public async Task<byte[]> ReadStampCropAsync(DocumentStampCropCapture capture, bool pixels, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); var source = capture.Source;
        int imageId = source.Baseline.Image.ImageId; Entry entry; TaskCompletionSource completion;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || savePreparations.ContainsKey(imageId) || stampReservations.ContainsKey(imageId) ||
                uncertainStamps.ContainsKey(imageId) || archiveMutationReservations.ContainsKey(imageId)) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (!owners.TryGetValue(imageId, out entry!) || !entry.Published || entry.Key.Origin != source.Baseline.Origin ||
                entry.Key.Image != source.Baseline.Image || entry.Retiring is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (entry.Waiters >= 16) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); savePreparations.Add(imageId, completion); entry.Waiters++;
        }
        finally { gate.Release(); }
        try
        {
            var opened = await entry.Opening!.WaitAsync(token).ConfigureAwait(false);
            if (opened.Session is not { } session || session.DraftId != source.DraftId) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var result = await session.ExecuteAsync(new ReadEditingStampCrop(capture, pixels), token).ConfigureAwait(false);
            if (result.Outcome == EditingRequestOutcome.Unchanged && result.StampCrop is { } bmp) return bmp;
            token.ThrowIfCancellationRequested();
            throw new DocumentSaveOperationException(result.SaveIssue ?? (result.Outcome == EditingRequestOutcome.Unavailable ? DocumentSaveIssue.Denied : DocumentSaveIssue.Conflict));
        }
        finally
        {
            try { await ReleaseWaiterAsync(entry).ConfigureAwait(false); }
            finally
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try { savePreparations.Remove(imageId); } finally { gate.Release(); completion.TrySetResult(); }
            }
        }
    }
}
