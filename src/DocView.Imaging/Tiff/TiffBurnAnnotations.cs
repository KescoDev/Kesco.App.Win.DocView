using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>One worker-owned Wang envelope and captured edit intent for explicit tiled TIFF Burn, including fresh raster notes, independent of window visibility.</summary>
/// <remarks>Created once per selected page in admission and once in writing, never retained document-wide.
/// Rasterizer borrows each transient decoded DIB; no native resource is retained between draws. Admission
/// validates visible source capabilities on a clipped one-pixel surface before file creation. Drawing uses
/// the same source coordinates at every tile boundary. Source/draft and output publication belong to caller.</remarks>
internal sealed class TiffBurnAnnotations
{
    private readonly WangAnnotationValues values;
    private readonly NativeOutputPage page;
    private readonly AnnotationRenderPlan layers;
    private readonly IAnnotationRasterizer rasterizer;
    private readonly AnnotationRasterTransform map;

    internal TiffBurnAnnotations(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory,
        NativeOutputPage page, NativeOutputPlan plan, IAnnotationRasterizer? rasterizer, CancellationToken token)
        : this(ReadTag(source, directory), source.Guard.Name, page, plan, rasterizer, token) { }

    /// <summary>Composes only newly authored local raster layers; absent native annotations never create source ordinals or guessed text encoding.</summary>
    internal static TiffBurnAnnotations ForRaster(NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        if (page.Page.Raster?.Orientation != 1 || !page.RemovedOrdinals.IsDefaultOrEmpty ||
            !page.Edits.IsDefault && page.Edits.Any(edit => edit.SourceOrdinal is not null)) throw new UnsupportedDocumentFeaturesException();
        return new([], plan.Sources[page.Source].FilePath, page, plan, rasterizer, token);
    }

    /// <summary>Borrows captured page intent and owns one source envelope; the backend and file lifetime stay with the worker.</summary>
    private TiffBurnAnnotations(byte[] data, string sourcePath, NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        this.page = page;
        this.rasterizer = rasterizer ?? throw new UnsupportedDocumentFeaturesException();
        if ((page.Page.Tiff?.Orientation ?? page.Page.Raster?.Orientation) != 1 || page.HasModifiedLayers && page.Edits.IsDefaultOrEmpty)
            throw new UnsupportedDocumentFeaturesException();
        values = WangAnnotationValueReader.Read(WangAnnotationEnvelope.TakeOwnership(data), plan.SourceCodePage ?? 0, token);
        // This private plan never crosses preview IPC and contains no viewer filter. The request holds
        // only source facts; actual output permission was checked by the Application owner separately.
        layers = new(new(sourcePath, page.Page.SourcePageIndex, 1, 1, SourceCodePage: plan.SourceCodePage),
            page.HasModifiedLayers, page.Edits, page.RemovedOrdinals);
        int width = (int)((page.QuarterTurns & 1) == 0 ? page.Crop.Width : page.Crop.Height);
        int height = (int)((page.QuarterTurns & 1) == 0 ? page.Crop.Height : page.Crop.Width);
        map = AnnotationPageGeometry.Map(page.Crop, page.QuarterTurns, width, height);
    }

    /// <summary>Loads at most one bounded Wang payload from the already validated TIFF directory.</summary>
    private static byte[] ReadTag(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory)
    {
        var tag = directory.Tags.SingleOrDefault(value => value.Number == 32932);
        byte[] data = tag is null ? [] : new byte[checked((int)tag.Bytes)];
        if (tag is not null) ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, data);
        return data;
    }

    /// <summary>Exercises all retained crop-visible primitive/font/DIB capabilities without allocating a full-size page or publishing pixels.</summary>
    internal void Preflight(CancellationToken token)
    {
        var bounds = new NativeAnnotationBounds(page.Crop.X, page.Crop.Y, page.Crop.Width, page.Crop.Height);
        Draw(new(1, 1, 1, [0, 0, 0, 255], 0), new(map, bounds, page.Page.DpiX, page.Page.DpiY), token);
    }

    /// <summary>Mutates one exclusive opaque tile; no filtering or output policy is inferred from window state.</summary>
    internal void DrawTile(PageFrame frame, int left, int top, int columns, int rows, CancellationToken token)
    {
        double determinant = map.XX * map.YY - map.XY * map.YX;
        (double X, double Y) Inverse(double x, double y)
        {
            x -= map.X; y -= map.Y;
            return ((map.YY * x - map.YX * y) / determinant, (-map.XY * x + map.XX * y) / determinant);
        }
        var first = Inverse(left, top); var last = Inverse(left + columns, top + rows);
        var visible = new NativeAnnotationBounds(Math.Min(first.X, last.X), Math.Min(first.Y, last.Y),
            Math.Abs(last.X - first.X), Math.Abs(last.Y - first.Y));
        var tileMap = map with { X = map.X - left, Y = map.Y - top };
        Draw(frame, new(tileMap, visible, page.Page.DpiX, page.Page.DpiY), token);
    }

    private void Draw(PageFrame frame, AnnotationRasterViewport viewport, CancellationToken token) =>
        rasterizer.Draw(frame, viewport, CheckedLayers(viewport.VisibleBounds, token), token);

    /// <summary>Unknown no-shape preview branches must never become successful destructive Burn of an opaque original.</summary>
    private IEnumerable<AnnotationRasterLayer> CheckedLayers(NativeAnnotationBounds visible, CancellationToken token)
    {
        foreach (var layer in WangAnnotationRasterSource.Layers(values, visible, layers, (int)page.Page.Width, (int)page.Page.Height, token))
        {
            if (layer.Kind == 0) throw new UnsupportedDocumentFeaturesException();
            yield return layer;
        }
    }
}
