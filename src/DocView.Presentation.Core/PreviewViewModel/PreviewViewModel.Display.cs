using System.Globalization;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    public EditorDisplayMode DisplayMode { get; private set; } = EditorDisplayMode.FitWidth;
    public double DisplayScale { get; private set; } = 1;
    private double effectiveDisplayScale = 1;
    public void SetDisplayMode(EditorDisplayMode mode)
    {
        if (!Enum.IsDefined(mode) || mode == EditorDisplayMode.PhysicalSize) return;
        DisplayMode = mode; PropertyChanged?.Invoke(this, new(nameof(DisplayMode)));
    }
    public bool SetDisplayPercent(string text, CultureInfo culture) =>
        double.TryParse(text.Trim().TrimEnd('%'), NumberStyles.Float, culture, out var percent) && SetDisplayScale(percent / 100);
    public bool SetDisplayScale(double scale)
    {
        if (!double.IsFinite(scale) || scale < EditorDisplayGeometry.MinimumScale || scale > EditorDisplayGeometry.MaximumScale) return false;
        DisplayScale = scale; DisplayMode = EditorDisplayMode.PixelPercent;
        PropertyChanged?.Invoke(this, new(nameof(DisplayScale))); return true;
    }
    public EditorDisplayLayout? CalculateDisplayLayout(EditorViewportMetrics metrics)
    {
        if (Frame is not { } overview) return null;
        var source = overview.SourceGeometry;
        bool pdf = source?.Space == "PdfPoints";
        var geometry = new EditingPageGeometry(source?.Width ?? overview.Width, source?.Height ?? overview.Height,
            pdf ? 72 : null, pdf ? 72 : null, pdf ? EditingCoordinateSpace.PdfPoints : EditingCoordinateSpace.Pixels);
        var page = new EditingPage(Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c11"),
            Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c12"), source?.PageIndex ?? PageIndex, geometry,
            new(source?.QuarterTurns ?? 0, false, false), geometry.Bounds);
        var result = EditorDisplayGeometry.For(page, DisplayMode, DisplayScale, metrics);
        effectiveDisplayScale = result.PixelScaleX; return result;
    }
    private Task ZoomDisplayAsync(int delta)
    {
        if (Frame is not null) SetDisplayScale(Math.Clamp(effectiveDisplayScale * (delta > 0 ? 1.25 : .8),
            EditorDisplayGeometry.MinimumScale, EditorDisplayGeometry.MaximumScale));
        return Task.CompletedTask;
    }
}
