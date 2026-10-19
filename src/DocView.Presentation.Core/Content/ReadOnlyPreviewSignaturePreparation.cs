using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>B10 readonly-viewer signing guard: checks actual displayed origin/document/variant and never fakes an image save.</summary>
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
    /// <summary>Checks displayed identity only; editor-aware composition must additionally consult its common draft host.</summary>
    internal static bool MatchesScope(PreviewViewModel preview, DocumentSignatureScope scope)
    {
        var selected = preview.SelectedVariant;
        return !preview.IsContentBusy && !preview.IsTransitionBusy &&
            preview.ContentContext == scope.Origin && preview.ContentDocumentId == scope.DocumentId && selected is not null &&
            (scope.ImageId is { } image ? selected == new DocumentContentKey(ContentVariantKind.Image, image) :
                selected == new DocumentContentKey(ContentVariantKind.ElectronicData, scope.DocumentId));
    }
}
