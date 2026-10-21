using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Optional immutable archive background rendering with separate demand and authority cancellation.</summary>
/// <remarks>Supersession may permit a bounded drain of an already dispatched response, but must never publish
/// the canceled result. Required cancellation includes owner, source and deadline and always preempts that drain.
/// Implementations without this port continue to receive ordinary hard cancellation.</remarks>
public interface IBackgroundImagePageRenderer
{
    /// <summary>Renders a base-only thumbnail, separating obsolete viewport demand from required cancellation.</summary>
    Task<PageFrame> RenderBackgroundThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
        int quarterTurns, CancellationToken supersession, CancellationToken required);

    /// <summary>Renders an immutable source region, separating obsolete viewport demand from required cancellation.</summary>
    Task<PageFrame> RenderBackgroundRegionAsync(DocumentImage image, int pageIndex, int width, int height,
        int quarterTurns, PageRenderRegion region, CancellationToken supersession, CancellationToken required);
}
