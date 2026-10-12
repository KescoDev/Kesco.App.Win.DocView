using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Authorized volatile overlays applied after reuse/decoding of an immutable file-only base rendition.</summary>
/// <remarks>Content catalog owns the awaited request/deadline. Inputs remain immutable, result belongs to caller.
/// Do not cache the returned frame using only TIFF/PDF source metadata; DB layers have independent revisions.</remarks>
public interface IDocumentPageOverlayComposer
{
    /// <summary>Rechecks the exact image/page and captured base rotation before/after composition; failure never returns a silently incomplete page.</summary>
    Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame baseFrame, CancellationToken token);
}

/// <summary>Shares the catalog's operation-local pre-render source review and owns the final source check.</summary>
/// <remarks>Final exact-origin metadata/rotation validation must occur after all overlay work, before returning pixels.</remarks>
public interface IValidatedSourcePageOverlayComposer : IDocumentPageOverlayComposer
{
    /// <summary>Uses the already validated pre-render source facts; never retains them for another request.</summary>
    Task<PageFrame> ComposeValidatedSourceAsync(DocumentReadContext context, DocumentImagePage source, int pageIndex,
        int viewQuarterTurns, PageFrame baseFrame, CancellationToken token);
}
