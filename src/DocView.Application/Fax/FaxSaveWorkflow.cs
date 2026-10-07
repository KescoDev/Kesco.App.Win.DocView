using DocView.Domain;

namespace DocView.Application;

/// <summary>Thin fax consumer of the actual B13 save coordinator, preserving association/contact/default authority.</summary>
/// <remarks>No second save pipeline/store. Composition first obtains a real DocumentFaxSaveCapture and owned
/// B13 source; this consumer rechecks exact fax association/rights and delegates its immutable request. The
/// coordinator owns duplicate identity/recovery and source cleanup. Unknown save never deletes fax originals.</remarks>
public sealed class FaxSaveWorkflow(IFaxWorkspaceStore store, DocumentSaveCoordinator save)
{
    /// <summary>Refuses an already saved/stale/unauthorized fax before the actual native/simulator B13 dispatch.</summary>
    public async Task<DocumentSaveResult> SaveAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate();
        var capture = request.Source.CapturedAcquisition()?.Capture;
        if (capture is null || request.Fax is null || capture.Facts.Fax != request.Fax || capture.Facts.ActorId != request.ActorId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var row = await store.ReadAsync(request.ActorId, request.Fax.FaxId, deadline.Token).ConfigureAwait(false);
        if (row is null || row.Id != request.Fax.FaxId || !row.Rights.Read || !row.Rights.Save ||
            (row.Direction == FaxDirection.Incoming) != request.Fax.Incoming)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (row.Saved) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return await save.SubmitAsync(request, deadline.Token).ConfigureAwait(false);
    }
}
