using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // The registry gate protects preparation identity against close/stamp/shutdown; no dependency await holds it.
    private readonly Dictionary<int, TaskCompletionSource> savePreparations = [];

    /// <summary>Finds the exact existing published draft and reserves it until its queue has observed output transfer.</summary>
    /// <remarks>Used only by DocumentSavePreparation. Never reopens a missing draft or fetches a later graph.
    /// One preparation per image/eight owners maximum; cancellation observes accepted queue completion before
    /// releasing the reservation. The new lease belongs to receiver, including failure candidates. This reservation
    /// ends after preparation, not after SQL dispatch: the independent output survives later edits/owner close.</remarks>
    internal async Task<IEditingArtifactLease> PrepareSaveOutputAsync(DocumentSaveRequest request,
        IDocumentSaveArtifactReceiver receiver, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(receiver); request.Validate();
        if (request.Source is not EditingDocumentSaveSource source) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        int imageId = source.Baseline.Image.ImageId; Entry entry; TaskCompletionSource completion;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || savePreparations.ContainsKey(imageId) ||
                stampReservations.ContainsKey(imageId) || uncertainStamps.ContainsKey(imageId) || archiveMutationReservations.ContainsKey(imageId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (!owners.TryGetValue(imageId, out entry!) || !entry.Published || entry.Key.Origin != source.Baseline.Origin ||
                (entry.Handle?.Key ?? entry.Key).Image != source.Baseline.Image)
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
            var result = await session.ExecuteAsync(new PrepareEditingSave(request, receiver), token).ConfigureAwait(false);
            if (result.SavePrepared is { } output && result.Outcome == EditingRequestOutcome.Unchanged)
            {
                if (request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Selection.Fragment is null &&
                    !request.Selection.RetainPageRemainder && request.Selection.Options is null &&
                    result.State?.Graph is { } graph && request.Selection.Format == graph.Format &&
                    request.Selection.ClientPageIndices.IsEmpty &&
                    (request.Selection.EditingPages.IsEmpty || request.Selection.EditingPages.SequenceEqual(graph.Pages.Where(page => page.IsIncluded).Select(page => page.Id))))
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        foreach (var prior in savedTickets.Where(pair => pair.Value.Source.DraftId == source.DraftId).Select(pair => pair.Key).ToArray()) savedTickets.Remove(prior);
                        savedTickets[request.OperationId] = new(entry, source, request.ActorId, request.Intent.ArchiveId, request.Required,
                            new(output.Id, output.PreferredOutput, output.NativePages.Length, output.Bytes, output.Sha256));
                    }
                    finally { gate.Release(); }
                }
                return output;
            }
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
