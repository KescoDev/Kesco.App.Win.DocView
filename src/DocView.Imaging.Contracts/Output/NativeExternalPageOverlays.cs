using System.Collections.Immutable;

namespace DocView.Imaging.Contracts;

/// <summary>Captured original-page DB appearances and independent annulment, without DB identities or authority.</summary>
/// <remarks>The enclosing owner freezes encoded memory through preparation/drain. Stamps are already in persisted display order.
/// Source geometry is the verified legacy stamp grid, before output crop/flips/rotation; finished baked editor inputs omit this value.</remarks>
public sealed record NativeExternalPageOverlays(StampPageSpace Page, ImmutableArray<EncodedStampLayer> Stamps, bool IsAnnulled)
{
    /// <summary>Whether page content needs an external appearance; an empty default preserves old native paths.</summary>
    public bool HasContent => IsAnnulled || !Stamps.IsDefaultOrEmpty;

    /// <summary>Checks captured metadata/encoded bounds without decoding artwork or reading any source.</summary>
    public void Validate()
    {
        if (Page is not { Width: > 0 and <= 200000, Height: > 0 and <= 200000 } ||
            !double.IsFinite(Page.DpiX) || !double.IsFinite(Page.DpiY) || Page.DpiX <= 0 || Page.DpiY <= 0 ||
            !Stamps.IsDefault && Stamps.Length > StampCompositionProtocol.MaximumLayers)
            throw new ArgumentException("Invalid native external overlay geometry.");
        if (!Stamps.IsDefaultOrEmpty)
            foreach (var stamp in Stamps)
            {
                ArgumentNullException.ThrowIfNull(stamp);
                StampCompositionProtocol.Validate(new StampCompositionLayerHeader(stamp.Placement, stamp.InternalMark, stamp.Encoded.Length));
            }
    }
}

/// <summary>One page's private binary-stream header; encoded appearances follow as separately bounded raw bytes.</summary>
public sealed record NativeExternalPageOverlayHeader(StampPageSpace Page, bool IsAnnulled, int StampCount);

/// <summary>Worker-only appearance backend, borrowed by native writers; it never reads DB/source files.</summary>
public interface INativeOutputOverlayRenderer
{
    /// <summary>Validates every artwork and geometry before a TIFF output is created, without allocating a source-sized page.</summary>
    void Preflight(NativeExternalPageOverlays overlays, CancellationToken token);
    /// <summary>Composes into one exclusive opaque tile using the original stamp-grid-to-tile map.</summary>
    void Draw(PageFrame tile, AnnotationRasterTransform pageToTile, NativeExternalPageOverlays overlays, CancellationToken token);
    /// <summary>Creates a bounded transparent one-page PDF overlay at the supplied normalized native physical size.</summary>
    byte[] CreatePdf(NativeExternalPageOverlays overlays, double width, double height, CancellationToken token);
}
