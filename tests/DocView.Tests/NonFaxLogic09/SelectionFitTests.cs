using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class SelectionFitTests
{
    [Theory]
    [InlineData(0, false, 4, 400, 800)]
    [InlineData(1, false, 5, 2500, 500)]
    [InlineData(2, false, 4, 1800, 2000)]
    [InlineData(3, false, 5, 1000, 2250)]
    [InlineData(0, true, 4, 1800, 800)]
    [InlineData(1, true, 5, 2500, 2250)]
    [InlineData(2, true, 4, 400, 2000)]
    [InlineData(3, true, 5, 1000, 500)]
    public void Source_selection_fits_and_scrolls_once_after_rotation_and_flip(int turns, bool flip, double scale, double x, double y)
    {
        var page = DocumentEditingStateTests.Page() with { Transform = new(turns, flip) };
        var fitted = EditorDisplayGeometry.FitSelection(page, new(100, 200, 50, 100), new(500, 400, 1.5, 2));
        Assert.Equal(scale, fitted.Scale); Assert.Equal(x, fitted.ScrollX); Assert.Equal(y, fitted.ScrollY);
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.PixelPercent, fitted.Scale, new(500, 400, 1.5, 2));
        Assert.InRange((long)layout.RenderWidth * layout.RenderHeight, 1, PageProtocol.MaxPixels);
        Assert.Equal(new EditingRectangle(0, 0, 600, 800), page.Crop);
    }

    [Fact]
    public void Fractional_pdf_selection_uses_legacy_source_grid_and_does_not_round_its_crop()
    {
        var page = DocumentEditingStateTests.Page(pdf: true) with { Crop = new(10.25, 20.5, 200, 300), Transform = new(1) };
        var selection = new EditingRectangle(40.5, 50.25, 50.125, 100.75);
        var fitted = EditorDisplayGeometry.FitSelection(page, selection, new(500, 400));
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.PixelPercent, fitted.Scale, new(500, 400));
        Assert.Equal(500, selection.Height * layout.Width / layout.Geometry.Width, 8);
        Assert.True(selection.Width * layout.Height / layout.Geometry.Height <= 400);
        Assert.Equal(new EditingRectangle(10.25, 20.5, 200, 300), page.Crop);
    }

    [Fact]
    public void Off_crop_or_empty_rectangle_is_rejected_and_tiny_selection_keeps_the_existing_zoom_limit()
    {
        var page = DocumentEditingStateTests.Page() with { Crop = new(100, 100, 300, 300) };
        Assert.Throws<ArgumentException>(() => EditorDisplayGeometry.FitSelection(page, new(50, 50, 100, 100), new(500, 400)));
        Assert.Throws<ArgumentException>(() => EditorDisplayGeometry.FitSelection(page, new(100, 100, 0, 1), new(500, 400)));
        Assert.Equal(EditorDisplayGeometry.MaximumScale, EditorDisplayGeometry.FitSelection(page, new(100, 100, 1, 1), new(500, 400)).Scale);
    }
}
