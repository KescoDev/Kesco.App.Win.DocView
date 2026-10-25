namespace DocView.Application;

public sealed partial class DocumentSessionRegistry
{
    /// <summary>Retires affected RAM snapshots in every live origin of one confirmed changed document.</summary>
    public async Task InvalidateDocumentAsync(int documentId, IReadOnlyCollection<int> imageIds,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        ArgumentNullException.ThrowIfNull(imageIds);
        if (imageIds.Any(id => id <= 0)) throw new ArgumentException("Invalid image identity.", nameof(imageIds));
        (DocumentSessionKey Key, DocumentContentCatalog Content)[] affected;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closed) return;
            affected = sessions.Where(pair => pair.Key.DocumentId == documentId && pair.Value.Retiring is null)
                .Select(pair => (pair.Key, pair.Value.Content)).ToArray();
        }
        finally { gate.Release(); }
        // Invalidating cancels display tokens; callbacks may synchronously release a view lease.
        // Never run those callbacks under the registry registration gate.
        foreach (var pair in affected)
        {
            if (imageIds.Count == 0) pair.Content.InvalidateDisplay(pair.Key.Context, documentId, "ConfirmedSave");
            else foreach (int imageId in imageIds.Distinct()) pair.Content.InvalidateDisplay(pair.Key.Context, documentId, "ConfirmedSave", imageId);
        }
    }
}
