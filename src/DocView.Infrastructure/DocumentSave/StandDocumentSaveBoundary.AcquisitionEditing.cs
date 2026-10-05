using DocView.Application;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentEditingAvailability> RecheckEditingSourceAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        return OwnedAsync("RecheckAcquisitionDraft", source.SourceId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            if (!Volatile.Read(ref directory).ActorEnabled) return DocumentEditingAvailability.Denied;
            try { _ = RequireFaxSource(current.State, source); }
            catch (DocumentSaveOperationException failure) when (failure.Issue == DocView.Domain.DocumentSaveIssue.Denied)
            { return DocumentEditingAvailability.Denied; }
            if (current.State.Operations.Any(value => value.FaxSourceId == source.SourceId))
                return DocumentEditingAvailability.Conflict;
            return ReadFaxFacts(current.State, source.Capture.Facts.Fax) == source.Capture.Facts
                ? DocumentEditingAvailability.Available : DocumentEditingAvailability.Conflict;
        }, token);
    }
}
