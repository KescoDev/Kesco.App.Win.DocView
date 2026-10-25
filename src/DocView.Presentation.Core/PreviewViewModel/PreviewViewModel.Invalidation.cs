namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Clears affected pixels and cancels stale publications using RAM only, without readmission or SQL.</summary>
    public void ClearSavedContent(int changedDocumentId, IReadOnlyCollection<int> imageIds, bool sharedCatalogAlreadyInvalidated = false)
    {
        ArgumentNullException.ThrowIfNull(imageIds);
        if (folder is null || documentId != changedDocumentId) return;
        if (SelectedImage is { } selected && imageIds.Count != 0 && !imageIds.Contains(selected.ImageId))
            return;
        variantTransition.Cancel(); contentLoading.Cancel(); loading.Cancel();
        pageRequestGeneration++; variantRequestGeneration++;
        Frame = null; InvalidatePreviewDetail(); thumbnails?.Clear(waitForOwnedAdmission: true);
        renderedMetadata = null; renderedContext = null; renderedDocumentId = 0;
        if (!sharedCatalogAlreadyInvalidated)
        {
            if (imageIds.Count == 0) content?.InvalidateDisplay(folder, documentId, "ConfirmedSave");
            else foreach (int imageId in imageIds.Distinct()) content?.InvalidateDisplay(folder, documentId, "ConfirmedSave", imageId);
        }
        preview?.InvalidateDisplay(folder, documentId);
        Status = "Изображение изменилось. Загрузка текущей редакции…";
    }

    /// <summary>Notification owner awaits a fresh read separately from the RAM-only confirmation observer.</summary>
    public Task RefreshSavedContentAsync(int changedDocumentId, CancellationToken token)
    {
        if (folder is null || documentId != changedDocumentId) return Task.CompletedTask;
        return content is not null || sessions is not null
            ? LoadContentAsync(SelectedVariant, token)
            : LoadAsync(requestedPage, requestedRotation, requestedResolution, token);
    }
}
