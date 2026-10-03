using System.Globalization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Projects newly authored layers onto a local JPEG/PNG/BMP preview without inventing native source annotations.</summary>
/// <remarks>PageDecoder lends the sealed source stream and owns the returned mutable base frame. This adapter
/// reads actual physical density for point fonts and uses already normalized EXIF coordinates; only the base
/// image decoder applies EXIF orientation. Author labels affect view filtering, never output or permissions.
/// All work is synchronous inside the bounded worker; parent termination owns the native deadline/cancellation.
/// A drawing failure discards the private frame and leaves the original raster/draft unchanged.</remarks>
internal static class RasterAnnotationPreview
{
    /// <summary>Validates absent source ordinals, lazily draws visible new layers, and returns no partially composed frame.</summary>
    internal static PageFrame Render(PageRequest request, AnnotationRenderPlan plan, Stream source,
        IRasterPageDecoder decoder, IAnnotationRasterizer? rasterizer)
    {
        if (!plan.Removed.IsDefaultOrEmpty || !plan.Edits.IsDefault && plan.Edits.Any(edit => edit.SourceOrdinal is not null))
            throw new FileMetadataMismatchException();
        if (plan.Edits.IsDefaultOrEmpty) return decoder.Render(request);
        string format = NativeSourceFormat.FromPath(request.FilePath) ?? throw new UnsupportedDocumentFeaturesException();
        var encoded = decoder.Inspect(request.FilePath, format); encoded.Validate();
        bool transpose = encoded.Orientation >= 5;
        int width = transpose ? encoded.Height : encoded.Width, height = transpose ? encoded.Width : encoded.Height;
        foreach (var edit in plan.Edits)
        {
            edit.Validate();
            if (edit.Bounds.X < 0 || edit.Bounds.Y < 0 || edit.Bounds.X + edit.Bounds.Width > width || edit.Bounds.Y + edit.Bounds.Height > height)
                throw new UnsupportedDocumentFeaturesException();
        }
        var frame = decoder.Render(request);
        if (plan.Mode == "Hidden") return frame;
        if (rasterizer is null) throw new UnsupportedDocumentFeaturesException();
        var region = request.Region ?? new PageRenderRegion(0, 0, width, height);
        region.ValidateWithin(width, height, integralPixels: true);
        var density = RasterDensityReader.Read(source, format);
        var visible = new NativeAnnotationBounds(region.X, region.Y, region.Width, region.Height);
        var viewport = new AnnotationRasterViewport(AnnotationPageGeometry.Map(region, request.QuarterTurns, frame.Width, frame.Height),
            visible, transpose ? density.Y : density.X, transpose ? density.X : density.Y);
        rasterizer.Draw(frame, viewport, Layers(plan), CancellationToken.None);
        return frame;
    }

    /// <summary>Matches legacy stable numeric index ordering and common author-group visibility without changing persistence intent.</summary>
    private static IEnumerable<AnnotationRasterLayer> Layers(AnnotationRenderPlan plan)
    {
        var groups = plan.Groups.IsDefault ? new HashSet<string>(StringComparer.Ordinal) : plan.Groups.ToHashSet(StringComparer.Ordinal);
        foreach (var edit in plan.Edits.OrderBy(edit => int.TryParse(edit.IndexLabel, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : int.MaxValue))
        {
            bool visible = plan.Mode switch
            {
                "All" => true,
                "CurrentGroup" => edit.Group == plan.CurrentGroup,
                "SelectedGroups" => edit.Group is { } group && groups.Contains(group),
                _ => false
            };
            if (!visible) continue;
            uint kind = edit.Kind switch { "Frame" => 5, "Marker" => 6, "Text" => 7, "Note" => 10, _ => throw new UnsupportedDocumentFeaturesException() };
            yield return new(kind, edit.Bounds, edit.Style, Text: edit.Text);
        }
    }
}
