namespace DocView.Imaging.Contracts;

/// <summary>Original page coordinates used by persisted stamp geometry, before saved/viewer rotations.</summary>
/// <remarks>TIFF uses native pixel dimensions and physical density. PDF uses the legacy integer raster grid,
/// with 200 DPI reduced for pages longer than 24 inches, never PDF points or viewport pixels. The producer must explicitly resolve
/// this space from actual source metadata; the compositor must not guess missing density.</remarks>
public sealed record StampPageSpace(int Width, int Height, double DpiX, double DpiY);

/// <summary>Source coordinate evidence captured during the same render, for correctly placing persisted DB overlays.</summary>
/// <remarks>Optional when native source-space parity is unknown. Not file/content authority or cache evidence;
/// producer owns exact mapping through crop/flip/rotation. Ordinary viewing must not invent missing stamp metadata.</remarks>
public sealed record StampPageView(StampPageSpace Page, AnnotationRasterTransform PageToFrame, int PageIndex, int QuarterTurns)
{
    /// <summary>Rejects malformed optional geometry on either side of IPC, without allocating native-sized page pixels.</summary>
    public void Validate()
    {
        if (Page is not { Width: > 0, Height: > 0 } page || !double.IsFinite(page.DpiX) || !double.IsFinite(page.DpiY) ||
            page.DpiX <= 0 || page.DpiY <= 0 || PageIndex < 0 || QuarterTurns is < 0 or > 3)
            throw new ArgumentException("Invalid stamp source geometry.");
        PageToFrame.Validate();
    }
}

/// <summary>Persisted one-page placement, expressed in clockwise-saved page coordinates rather than WPF DIPs.</summary>
/// <remarks>Zoom is not a rendering input: the verified legacy RawStamp/DrawStamps path ignores it. Keep its
/// original DB value in the application signature revision. Saved page rotation and actual stamp angle differ.</remarks>
public sealed record StampPlacement(int X, int Y, int SavedPageRotation, int StampRotation);

/// <summary>One immutable borrowed stamp image and its bitmap-edge-to-original-page affine layout.</summary>
/// <remarks>Producer owns image memory until the sequential consumer advances. No bitmap copy is required
/// for page/stamp rotation. Ordering belongs to the producer (persisted identity order for existing DB layers).</remarks>
public sealed record StampRasterLayer(AnnotationRasterImage Image, AnnotationRasterTransform BitmapToPage);

/// <summary>Worker-local overlay compositor, independent of the desktop framework, signing or save authority.</summary>
public interface IStampRasterizer
{
    /// <summary>Draws ordered borrowed stamp pixels directly into one exclusively owned opaque BGRA destination.</summary>
    /// <remarks>The caller owns the base frame and must discard it on failure/cancellation. No layer/native
    /// handle is retained; enumeration is sequential. CPU/native work runs only in the parent's bounded worker
    /// process. The producer composes source crop/rotation/flip once in pageToFrame; no implicit transforms.</remarks>
    void Draw(PageFrame frame, AnnotationRasterTransform pageToFrame, IEnumerable<StampRasterLayer> layers, CancellationToken token);
}
