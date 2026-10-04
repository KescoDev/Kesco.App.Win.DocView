using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Combines exact readonly signature scope with the common desktop draft preparation port.</summary>
/// <remarks>Composition creates one adapter per readonly signature panel. The callback routes to the
/// shared editing host on the presentation context; no second draft, fake save or permission derives from
/// readonly pixels. Caller owns the cancellable preparation task before B11 reserves/writes the signature.</remarks>
public sealed class EditorAwareSignaturePreparation(PreviewViewModel preview,
    Func<DocumentSignatureScope, CancellationToken, Task<EditingHostDecision>> prepare) : ISignatureDocumentPreparation
{
    /// <inheritdoc />
    public async Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token) =>
        !token.IsCancellationRequested && ReadOnlyPreviewSignaturePreparation.MatchesScope(preview, scope) &&
        (await prepare(scope, token)).Allowed && !token.IsCancellationRequested &&
        ReadOnlyPreviewSignaturePreparation.MatchesScope(preview, scope);
}
