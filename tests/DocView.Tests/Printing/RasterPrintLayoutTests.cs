using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;

namespace DocView.Tests.Printing;

public sealed class RasterPrintLayoutTests
{
    [Fact]
    public void FitHonorsHardwareAndUserMarginsWithoutStretching()
    {
        var layout = PrintPageLayout.Calculate(PrintScale.Fit, new(25.4, 0, 0, 0), 50.8, 25.4,
            384, 384, 20, 30, 344, 324);
        Assert.Equal(96, layout.X, 8); Assert.Equal(30, layout.Y, 8);
        Assert.Equal(268, layout.Width, 8); Assert.Equal(134, layout.Height, 8);
        Assert.Equal(324, layout.ClipHeight, 8);
    }

    [Fact]
    public void OriginalKeepsPhysicalSizeAndPixelPreviewClipsInsteadOfRescaling()
    {
        var request = PrintWorkflowTests.Request() with { Scale = PrintScale.Original, Margins = new(0, 0, 0, 0) };
        // Four real colored quadrants; the right half lies outside a 1-inch paper sheet.
        byte[] pixels = [0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 0, 0, 0, 255];
        var page = new PrintRasterPage(Guid.NewGuid(), new PageFrame(1, 2, 2, pixels, 0), 50.8, 25.4);
        var surface = new PrintSurface(96, 96, 0, 0, 96, 96, 300, 300);
        var preview = RasterPrintPreview.Create(request, surface, page, default, 96);
        Assert.Equal(96, preview.Width); Assert.Equal(96, preview.Height);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, preview.Pixels.AsSpan((20 * 96 + 90) * 4, 4).ToArray());
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, preview.Pixels.AsSpan((80 * 96 + 90) * 4, 4).ToArray());
        var fit = RasterPrintPreview.Create(request with { Scale = PrintScale.Fit }, surface, page, default, 96);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, fit.Pixels.AsSpan((10 * 96 + 90) * 4, 4).ToArray());
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, fit.Pixels.AsSpan((80 * 96 + 90) * 4, 4).ToArray());
    }
}
