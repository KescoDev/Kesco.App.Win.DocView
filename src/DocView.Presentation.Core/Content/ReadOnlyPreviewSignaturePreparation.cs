using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Защита подписания в просмотре для чтения: проверяет фактические показанные происхождение, документ и вариант без фиктивного сохранения изображения.</summary>
/// <remarks>B10 exposes only local view rotation/zoom, no persisted editing session. Once B12 installs a persistent
/// transition guard, this fallback refuses signing until composition supplies the real force-save preparation port.
/// It performs no I/O and must be called on the owning presentation context before the signature history reservation.</remarks>
public sealed class ReadOnlyPreviewSignaturePreparation(PreviewViewModel preview) : ISignatureDocumentPreparation
{
    /// <inheritdoc />
    public Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(preview.AllowsReadOnlySignaturePreparation && MatchesScope(preview, scope));
    }
    /// <summary>Проверяет только показанный идентификатор; композиция с редактором обязана дополнительно проверить общий узел черновиков.</summary>
    internal static bool MatchesScope(PreviewViewModel preview, DocumentSignatureScope scope)
    {
        var selected = preview.SelectedVariant;
        return !preview.IsContentBusy && !preview.IsTransitionBusy &&
            preview.ContentContext == scope.Origin && preview.ContentDocumentId == scope.DocumentId && selected is not null &&
            (scope.ImageId is { } image ? selected == new DocumentContentKey(ContentVariantKind.Image, image) :
                selected == new DocumentContentKey(ContentVariantKind.ElectronicData, scope.DocumentId));
    }
}
