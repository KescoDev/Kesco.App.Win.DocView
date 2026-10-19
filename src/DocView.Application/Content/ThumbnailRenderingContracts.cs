using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Bounded worker refusal facts used for thumbnail retry admission, without raw paths or native messages.</summary>
public sealed class ThumbnailRenderException(string code, PageFailureDiagnostic? diagnostic, string message) : Exception(message)
{
    /// <summary>Validated protocol outcome, separate from user-facing text.</summary>
    public string Code { get; } = code;
    /// <summary>Validated scalar source/page refusal; never original content.</summary>
    public PageFailureDiagnostic? Diagnostic { get; } = diagnostic;
}

/// <summary>Explicit base-only renderer; absence must not silently call the full layered renderer.</summary>
public interface IThumbnailImagePageRenderer
{
    /// <summary>Reads the authorized base source with the same geometry/integrity checks and no separate overlays.</summary>
    Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token);
}
/// <summary>Additive editor port; the shared session owner forwards RenderEditingPage.Purpose here.</summary>
public interface IEditingThumbnailArtifactRenderer
{
    /// <summary>Renders only base-page physical edits; separate source/draft annotations are excluded.</summary>
    Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int maxWidth, int maxHeight, CancellationToken token);
}
