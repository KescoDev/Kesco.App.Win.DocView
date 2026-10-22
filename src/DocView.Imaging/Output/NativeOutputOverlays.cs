using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Technical admission and original-grid transforms for frozen output appearances; no source or DB access.</summary>
internal static class NativeOutputOverlays
{
    internal static bool Has(NativeOutputPage page) => page.ExternalOverlays?.HasContent == true;

    internal static void Validate(NativeOutputPlan plan, INativeOutputOverlayRenderer? renderer, CancellationToken token)
    {
        long bytes = 0; int count = 0;
        foreach (var intent in plan.Pages)
        {
            if (intent.ExternalOverlays is not { HasContent: true } overlays) continue;
            token.ThrowIfCancellationRequested(); overlays.Validate();
            var page = intent.Page;
            StampPageSpace expected;
            if (page.Pdf is not null) expected = StampGeometry.PdfPageSpace(page.Width, page.Height);
            else
            {
                if (page.DpiX is not > 0 || page.DpiY is not > 0 || page.Tiff is { Orientation: not 1 } && !overlays.Stamps.IsDefaultOrEmpty)
                    throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.PhysicalGeometry);
                expected = new(checked((int)page.Width), checked((int)page.Height), page.DpiX.Value, page.DpiY.Value);
            }
            if (overlays.Page != expected) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.PhysicalGeometry);
            if (!overlays.Stamps.IsDefaultOrEmpty) foreach (var stamp in overlays.Stamps)
            {
                bytes = checked(bytes + stamp.Encoded.Length); count++;
                if (bytes > NativeOutputProtocol.MaximumOverlayEncodedBytes || count > NativeOutputProtocol.MaximumOverlayStamps)
                    throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.OutputCapacity);
            }
            (renderer ?? throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.RetainedLayers)).Preflight(overlays, token);
        }
    }

    internal static void DrawTile(NativeOutputPage intent, PageFrame frame, int left, int top,
        INativeOutputOverlayRenderer? renderer, CancellationToken token)
    {
        if (intent.ExternalOverlays is not { HasContent: true } overlays) return;
        int width = checked((int)((intent.QuarterTurns & 1) == 0 ? intent.Crop.Width : intent.Crop.Height));
        int height = checked((int)((intent.QuarterTurns & 1) == 0 ? intent.Crop.Height : intent.Crop.Width));
        var map = AnnotationPageGeometry.Map(intent.Crop, intent.QuarterTurns, width, height);
        // TIFF/PDF-to-TIFF conversion retains the original legacy pixel grid in its normalized raster intent.
        var tile = map with { X = map.X - left, Y = map.Y - top };
        (renderer ?? throw new UnsupportedDocumentFeaturesException()).Draw(frame, tile, overlays, token);
    }
}
