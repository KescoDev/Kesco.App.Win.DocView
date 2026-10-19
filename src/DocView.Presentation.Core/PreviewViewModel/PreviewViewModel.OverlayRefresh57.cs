using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Уведомление об успешном обновлении составных пикселей, независимое от неизменяемой версии файла.</summary>
    public long OverlayRevision { get; private set; }
    /// <summary>Обновляет составные пиксели полной страницы после подтверждения подписи без сброса базовых миниатюр.</summary>
    /// <remarks>Called/awaited by the owner's existing notification consumer. Page source/access and fresh
    /// overlays are still read by the catalog. Latest navigation cancels late publication; draft guards remain owned
    /// by the editing host. False means the context moved or rendition failed, never a failed signature mutation.</remarks>
    public async Task<bool> RefreshOverlaysAsync(DocumentSignatureScope scope, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (IsContentBusy || IsTransitionBusy || folder != scope.Origin || documentId != scope.DocumentId ||
            SelectedVariant != new DocumentContentKey(ContentVariantKind.Image, scope.ImageId ?? 0) || selectedMetadata is null)
            return false;
        var image = selectedMetadata; var context = folder; int page = requestedPage;
        bool published = false;
        content?.InvalidateDisplay(context,scope.DocumentId,"ConfirmedSignatureChange",scope.ImageId);
        await LoadAsync(page, requestedRotation, requestedResolution, token, preserveScroll: true, onPublished: () => published = true, prepareImage: true);
        token.ThrowIfCancellationRequested();
        bool current = published && folder == context && documentId == scope.DocumentId && selectedMetadata == image &&
            requestedPage == page && PageIndex == page && Frame is not null;
        if (current) { OverlayRevision++; PropertyChanged?.Invoke(this, new(nameof(OverlayRevision))); }
        if (!current && folder == context && selectedMetadata == image && requestedPage == page && Frame is null)
            Status = "Подпись изменена, обновление изображения не удалось. Обновите просмотр.";
        return current;
    }
}
