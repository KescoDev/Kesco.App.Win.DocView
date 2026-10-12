using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class EditorDisplayGeometryTests
{
    [Fact]
    public void FitScrollbarThresholdIsDecidedWithoutPreviousViewportFeedback()
    {
        var page = DocumentEditingStateTests.Page() with { Geometry = new(8, 8, 96, 96, EditingCoordinateSpace.Pixels), Crop = new(0, 0, 8, 8) };
        var panel = new EditorViewportMetrics(376, 369);
        var policy = EditorScrollBarPolicy.For(page, EditorDisplayMode.FitWidth, panel);
        Assert.Equal(new EditorScrollBarPolicy(false, true), policy);
        // Once the vertical track is reserved, this page fits vertically. The decision
        // still comes from the same outer panel, instead of removing the bar and cycling.
        Assert.True(EditorDisplayGeometry.For(page, EditorDisplayMode.FitWidth, 1, new(359, 369)).Height < panel.Height);
        Assert.Equal(policy, EditorScrollBarPolicy.For(page, EditorDisplayMode.FitWidth, panel));
        Assert.Equal(new EditorScrollBarPolicy(false, false), EditorScrollBarPolicy.For(page, EditorDisplayMode.FitWidth, new(376, 400)));
        Assert.Equal(new EditorScrollBarPolicy(true, false), EditorScrollBarPolicy.For(page, EditorDisplayMode.FitHeight, new(369, 376)));
        Assert.Equal(new EditorScrollBarPolicy(false, false), EditorScrollBarPolicy.For(page, EditorDisplayMode.FitPage, panel));
        Assert.Equal(new EditorScrollBarPolicy(null, null), EditorScrollBarPolicy.For(page, EditorDisplayMode.PixelPercent, panel));
        Assert.Equal(policy, EditorScrollBarPolicy.For(EditorDisplayMode.FitWidth, EditorDisplayGeometry.For(page, EditorDisplayMode.FitWidth, 1, panel), panel));
    }
    [Fact]
    public void PhysicalSizeUsesIndependentSourceAndMonitorAxesAfterRotation()
    {
        var page = DocumentEditingStateTests.Page() with { Transform = new(1) };
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.PhysicalSize, 1, new(1000, 700, 1.5, 2, 120, 144));
        Assert.Equal(800d / 300 * 120 / 1.5, layout.Width, 8);
        Assert.Equal(600d / 200 * 144 / 2, layout.Height, 8);
        var native = new EditingPoint(217.25, 319.75);
        AssertPoint(native, layout.ToDisplayedNative(layout.ToView(native)));
    }

    [Fact]
    public void MissingPhysicalMonitorDensityCannotSilentlyUseLogical96Dpi()
    {
        Assert.Throws<NotSupportedException>(() => EditorDisplayGeometry.For(DocumentEditingStateTests.Page(),
            EditorDisplayMode.PhysicalSize, 1, new(1000, 700, 1.5, 1.5)));
    }

    [Theory]
    [InlineData(EditorDisplayMode.FitWidth, 900, 1200)]
    [InlineData(EditorDisplayMode.FitHeight, 450, 600)]
    [InlineData(EditorDisplayMode.FitPage, 450, 600)]
    [InlineData(EditorDisplayMode.PixelPercent, 1200, 1600)]
    public void FitUsesSourcePixelAspectRatherThanChangingItForUnequalDpi(EditorDisplayMode mode, double width, double height)
    {
        var layout = EditorDisplayGeometry.For(DocumentEditingStateTests.Page(), mode, 2, new(900, 600));
        Assert.Equal(width, layout.Width); Assert.Equal(height, layout.Height);
    }

    [Fact]
    public void MaximumZoomKeepsFullCoordinateSpaceButBoundsNativeAllocation()
    {
        var layout = EditorDisplayGeometry.For(DocumentEditingStateTests.Page(), EditorDisplayMode.PixelPercent, 100, new(900, 600, 2, 2));
        Assert.Equal(60000, layout.Width); Assert.Equal(80000, layout.Height);
        Assert.InRange(layout.RenderWidth, 1, PageProtocol.MaxDimension);
        Assert.InRange(layout.RenderHeight, 1, PageProtocol.MaxDimension);
        Assert.InRange((long)layout.RenderWidth * layout.RenderHeight, 1, PageProtocol.MaxPixels);
        AssertPoint(new(600, 800), layout.ToDisplayedNative(new(layout.Width, layout.Height)));
    }

    [Fact]
    public void FractionalPdfCropAndOffPageOverlayRoundTripWithoutRoundingOrClipping()
    {
        var page = DocumentEditingStateTests.Page(pdf: true) with { Crop = new(10.25, 20.5, 123.75, 234.125), Transform = new(3) };
        var layout = EditorDisplayGeometry.For(page, EditorDisplayMode.FitPage, 1, new(713.5, 417.25, 1.25, 1.5));
        Assert.Equal(234.125, layout.Geometry.Width); Assert.Equal(123.75, layout.Geometry.Height);
        foreach (var point in new[] { new EditingPoint(0, 0), new EditingPoint(100.125, 101.75), new EditingPoint(-12.75, 900.25) })
            AssertPoint(point, layout.ToDisplayedNative(layout.ToView(point)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidViewportOrDensityIsRejectedBeforeRequestingNativePixels(double invalid)
    {
        var page = DocumentEditingStateTests.Page();
        Assert.Throws<ArgumentException>(() => EditorDisplayGeometry.For(page, EditorDisplayMode.FitPage, 1, new(invalid, 600)));
        Assert.Throws<ArgumentException>(() => EditorDisplayGeometry.For(page, EditorDisplayMode.FitPage, 1, new(900, 600, invalid)));
        Assert.Throws<ArgumentException>(() => EditorDisplayGeometry.For(page, EditorDisplayMode.PhysicalSize, 1, new(900, 600, 1, 1, invalid, 100)));
    }

    [Fact]
    public void InvalidPointerIsRejectedRatherThanProducingAnInvalidAnnotation()
    {
        var layout = EditorDisplayGeometry.For(DocumentEditingStateTests.Page(), EditorDisplayMode.FitPage, 1, new(900, 600));
        Assert.Throws<ArgumentException>(() => layout.ToDisplayedNative(new(double.NaN, 1)));
        Assert.Throws<ArgumentException>(() => layout.ToView(new(1, double.PositiveInfinity)));
    }

    private static void AssertPoint(EditingPoint expected, EditingPoint actual)
    { Assert.Equal(expected.X, actual.X, 8); Assert.Equal(expected.Y, actual.Y, 8); }
}
