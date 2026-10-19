namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    /// <summary>Lends a thread-safe revision observer for one exact archived draft; never grants release rights.</summary>
    public async Task<DocumentEditingSubscription> ObserveTransportOutputAsync(EditingDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            int imageId = source.Baseline.Image.ImageId;
            if (disposed || Volatile.Read(ref closing) != 0 || !owners.TryGetValue(imageId, out var entry) || !entry.Published ||
                entry.Retiring is not null || entry.Handle is not { } owner || owner.DraftId != source.DraftId ||
                owner.Key.Origin != source.Baseline.Origin || owner.Key.Image != source.Baseline.Image)
                throw new DocumentSaveOperationException(Domain.DocumentSaveIssue.Conflict);
            return owner.Subscribe();
        }
        finally { gate.Release(); }
    }
}
