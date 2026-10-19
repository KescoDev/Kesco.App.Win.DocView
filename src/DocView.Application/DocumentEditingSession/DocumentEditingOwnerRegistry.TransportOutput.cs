namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    /// <summary>Предоставляет потокобезопасного наблюдателя версии одного точного архивного черновика; не даёт прав освобождения.</summary>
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
