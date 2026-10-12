using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class EditorDetailGeometryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NativeRasterOverviewNeedsNoSecondDecodeWhenEnlarged(int turns)
    {
        var page = new EditingPage(Guid.NewGuid(), Guid.NewGuid(), 0, new(600, 800, 200, 200, EditingCoordinateSpace.Pixels),
            new(turns, false, false), new(0, 0, 600, 800));
        var metrics = new EditorViewportMetrics(900, 650, 1.5, 1.5);
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.PixelPercent, 2, metrics);
        Assert.True(layout.RenderWidth >= layout.Geometry.Width);
        Assert.True(layout.RenderHeight >= layout.Geometry.Height);
        Assert.Null(EditorDetailGeometry.For(page, layout, metrics, 0, 0));
        var reduced = layout with { RenderWidth = (int)layout.Geometry.Width / 2, RenderHeight = (int)layout.Geometry.Height / 2 };
        Assert.NotNull(EditorDetailGeometry.For(page, reduced, metrics, 0, 0));
    }
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, true, true)]
    public void SourceRoiCoversVisibleAreaAndRetainsFullPageOverlayGeometry(int turns, bool flipX, bool flipY)
    {
        var page = new EditingPage(Guid.NewGuid(), Guid.NewGuid(), 0, new(12000, 16000, 200, 300, EditingCoordinateSpace.Pixels),
            new(turns, flipX, flipY), new(100, 200, 11000, 15000));
        var metrics = new EditorViewportMetrics(900, 650, 1.5, 2);
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.PixelPercent, 2, metrics);
        var detail = Assert.IsType<EditorDetailViewport>(EditorDetailGeometry.For(page, layout, metrics, 317.25, 719.5));
        Assert.Equal(detail.Source, detail.Source.Intersect(page.Crop));
        Assert.Equal(Math.Floor(detail.Source.X), detail.Source.X); Assert.Equal(Math.Floor(detail.Source.Y), detail.Source.Y);
        Assert.True(detail.Placement.X <= 317.25); Assert.True(detail.Placement.Y <= 719.5);
        Assert.True(detail.Placement.Right >= 1217.25); Assert.True(detail.Placement.Bottom >= 1369.5);
        Assert.InRange((long)detail.Width * detail.Height, 1, PageProtocol.MaxPixels);
        var output = page.Transform.OutputGeometry(page.Geometry, detail.Source);
        Assert.True(detail.Width <= output.Width && detail.Height <= output.Height);
        var mapped = layout.ToView(page.Transform.ToDisplay(new(detail.Source.X, detail.Source.Y), page.Crop));
        Assert.InRange(mapped.X, detail.Placement.X, detail.Placement.Right);
        Assert.InRange(mapped.Y, detail.Placement.Y, detail.Placement.Bottom);
    }

    [Fact]
    public void PdfKeepsFractionalPointsAndFitPageNeedsNoDetail()
    {
        var page = new EditingPage(Guid.NewGuid(), Guid.NewGuid(), 0, new(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints),
            new(1, true), new(10.25, 20.75, 500.5, 700.25));
        var metrics = new EditorViewportMetrics(800, 600, 1.25, 1.5);
        var fit = EditorDisplayGeometry.For(page, EditorDisplayMode.FitPage, 1, metrics);
        Assert.Null(EditorDetailGeometry.For(page, fit, metrics, 0, 0));
        var zoom = EditorDisplayGeometry.For(page, EditorDisplayMode.PixelPercent, 10, metrics);
        var detail = Assert.IsType<EditorDetailViewport>(EditorDetailGeometry.For(page, zoom, metrics, 417.3, 91.7));
        Assert.True(detail.Source.X != Math.Floor(detail.Source.X) || detail.Source.Y != Math.Floor(detail.Source.Y));
        Assert.Equal(detail.Source, detail.Source.Intersect(page.Crop));
        Assert.True(detail.Width > detail.Source.Height); // PDF is rendered at requested density, not native raster pixels.
    }
}
