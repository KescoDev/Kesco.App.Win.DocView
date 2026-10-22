using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Worker-local captured stamp and annulment appearances; no whole source raster, DB, filesystem or WPF state.</summary>
/// <remarks>Only small layout metadata is cached for this request. Artwork is decoded sequentially, and TIFF tiles skip
/// nonintersecting stamps before decode. Encoded memory stays owned by the immutable plan until the worker drains.</remarks>
public sealed class SkiaNativeOutputOverlays(Func<ReadOnlyMemory<byte>, bool, CancellationToken, StampBitmap> decode) : INativeOutputOverlayRenderer
{
    private sealed record Layout(EncodedStampLayer Source, AnnotationRasterTransform Map, int Width, int Height);
    private readonly Dictionary<NativeExternalPageOverlays, Layout[]> layouts = [];

    /// <inheritdoc />
    public void Preflight(NativeExternalPageOverlays overlays, CancellationToken token)
    {
        overlays.Validate(); if (layouts.ContainsKey(overlays)) return;
        var result = new List<Layout>();
        if (!overlays.Stamps.IsDefaultOrEmpty) foreach (var stamp in overlays.Stamps)
        {
            token.ThrowIfCancellationRequested(); var bitmap = decode(stamp.Encoded, stamp.InternalMark, token);
            result.Add(new(stamp, StampGeometry.BitmapToPage(overlays.Page, bitmap, stamp.Placement), bitmap.Image.Width, bitmap.Image.Height));
        }
        if (overlays.IsAnnulled)
        {
            using var face = SKTypeface.FromFamilyName("Arial") ?? throw new NotSupportedException("Annulment typeface unavailable.");
            using var font = new SKFont(face, 12); if (font.Metrics.Descent - font.Metrics.Ascent <= 0) throw new NotSupportedException("Annulment font metrics unavailable.");
        }
        layouts.Add(overlays, result.ToArray());
    }

    /// <inheritdoc />
    public void Draw(PageFrame tile, AnnotationRasterTransform pageToTile, NativeExternalPageOverlays overlays, CancellationToken token)
    {
        Preflight(overlays, token); pageToTile.Validate();
        if (tile.Pixels.LongLength != (long)tile.Width * tile.Height * 4 || (long)tile.Width * tile.Height > PageProtocol.MaxPixels)
            throw new NotSupportedException("Invalid external overlay tile.");
        var pin = GCHandle.Alloc(tile.Pixels, GCHandleType.Pinned);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(tile.Width, tile.Height, SKColorType.Bgra8888, SKAlphaType.Opaque), pin.AddrOfPinnedObject(), checked(tile.Width * 4))
                ?? throw new NotSupportedException("External overlay tile unavailable.");
            SkiaStampRasterizer.DrawLayers(surface.Canvas, pageToTile, Layers(overlays, pageToTile, tile.Width, tile.Height, token), token);
            if (overlays.IsAnnulled) DrawTitle(surface.Canvas, overlays.Page, pageToTile, token);
            surface.Canvas.Flush();
        }
        finally { pin.Free(); }
    }

    /// <inheritdoc />
    public byte[] CreatePdf(NativeExternalPageOverlays overlays, double width, double height, CancellationToken token)
    {
        Preflight(overlays, token);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is <= 0 or > 200000 || height is <= 0 or > 200000)
            throw new NotSupportedException("Invalid external PDF overlay dimensions.");
        var map = new AnnotationRasterTransform(width / overlays.Page.Width, 0, 0, height / overlays.Page.Height, 0, 0);
        using var stream = new SKDynamicMemoryWStream();
        using var document = SKDocument.CreatePdf(stream) ?? throw new NotSupportedException("External overlay PDF backend unavailable.");
        try
        {
            var canvas = document.BeginPage((float)width, (float)height) ?? throw new NotSupportedException("External overlay PDF page unavailable.");
            SkiaStampRasterizer.DrawLayers(canvas, map, Layers(overlays, null, 0, 0, token), token, copyForRetainedCanvas: true);
            if (overlays.IsAnnulled) DrawTitle(canvas, overlays.Page, map, token);
            token.ThrowIfCancellationRequested(); document.EndPage(); document.Close();
        }
        catch { document.Abort(); throw; }
        if (stream.BytesWritten is <= 0 or > IPdfAnnotationAppearance.MaximumBytes) throw new NotSupportedException("External overlay PDF byte limit exceeded.");
        using var data = stream.DetachAsData(); return data.ToArray();
    }

    private IEnumerable<StampRasterLayer> Layers(NativeExternalPageOverlays overlays, AnnotationRasterTransform? target, int width, int height, CancellationToken token)
    {
        foreach (var layout in layouts[overlays])
        {
            token.ThrowIfCancellationRequested();
            if (target is not null)
            {
                var map = target.Value;
                var points = new[] { layout.Map.Map(0, 0), layout.Map.Map(layout.Width, 0), layout.Map.Map(0, layout.Height), layout.Map.Map(layout.Width, layout.Height) }
                    .Select(point => map.Map(point.X, point.Y)).ToArray();
                if (points.Max(p => p.X) < -1 || points.Max(p => p.Y) < -1 || points.Min(p => p.X) > width + 1 || points.Min(p => p.Y) > height + 1) continue;
            }
            var bitmap = decode(layout.Source.Encoded, layout.Source.InternalMark, token);
            yield return new(bitmap.Image, layout.Map);
        }
    }

    private static void DrawTitle(SKCanvas canvas, StampPageSpace page, AnnotationRasterTransform map, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var face = SKTypeface.FromFamilyName("Arial") ?? throw new NotSupportedException("Annulment typeface unavailable.");
        using var font = new SKFont(face, 12);
        double diagonal = Math.Sqrt((double)page.Width * page.Width + (double)page.Height * page.Height);
        double height = font.Metrics.Descent - font.Metrics.Ascent;
        font.Size = (float)(12 * diagonal * .025 / height); height = font.Metrics.Descent - font.Metrics.Ascent;
        const string word = "Аннулировано "; double textWidth = font.MeasureText(word);
        int count = Math.Clamp((int)Math.Ceiling(diagonal / textWidth) + 1, 1, 100);
        string title = string.Concat(Enumerable.Repeat(word, count));
        using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = true };
        int save = canvas.Save();
        try
        {
            canvas.SetMatrix(new SKMatrix((float)map.XX, (float)map.YX, (float)map.X, (float)map.XY, (float)map.YY, (float)map.Y, 0, 0, 1));
            canvas.Translate(page.Width / 2f, page.Height / 2f); canvas.RotateDegrees((float)(Math.Atan2(page.Height, page.Width) * 180 / Math.PI));
            double y = -height / 2, correction = Math.Max((double)page.Height / page.Width, (double)page.Width / page.Height);
            canvas.DrawText(title, (float)(-(diagonal / 2 + y * correction)), (float)(y - font.Metrics.Ascent), SKTextAlign.Left, font, paint);
        }
        finally { canvas.RestoreToCount(save); }
    }
}
