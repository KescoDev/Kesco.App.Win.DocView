using System.Collections.Immutable;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Actual printer media and imageable rectangle, in 1/96-inch units, plus driver raster resolution.</summary>
public sealed record PrintSurface(double Width, double Height, double Left, double Top,
    double PrintableWidth, double PrintableHeight, int DpiX, int DpiY)
{
    /// <summary>Rejects absent/contradictory driver geometry rather than guessing paper or hard margins.</summary>
    public bool IsValid() => new[] { Width, Height, Left, Top, PrintableWidth, PrintableHeight }.All(double.IsFinite) &&
        Width is > 0 and <= 19200 && Height is > 0 and <= 19200 && Left >= 0 && Top >= 0 &&
        PrintableWidth > 0 && PrintableHeight > 0 && Left + PrintableWidth <= Width + .1 && Top + PrintableHeight <= Height + .1 &&
        DpiX is >= 72 and <= 2400 && DpiY is >= 72 and <= 2400;
}

/// <summary>One actual captured page after crop/transform/group-filter/annotation/stamp rendering.</summary>
/// <remarks>Physical size is the final cropped/rotated size, independent of the bounded raster dimensions.
/// No placeholder pixels or physical-size guess is permitted. Producer owns source handles until ReleaseAsync.</remarks>
public sealed record PrintRasterPage(Guid PageId, PageFrame Frame, double WidthMillimetres, double HeightMillimetres);

/// <summary>B14 native producer seam retaining Print audit/physical-mark/source holds through spool submission.</summary>
public interface IPreparedRasterPrint : IPreparedPrint
{
    /// <summary>Exact selected page IDs in captured print order; a page can occur only once before copies.</summary>
    ImmutableArray<Guid> OrderedPageIds { get; }
    /// <summary>Renders real source content and selected annotations/stamps at the actual driver resolution.</summary>
    ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token);
}

/// <summary>Finite printer reads in an isolated Windows driver process, independent of any print effect.</summary>
public interface IPrinterCatalog
{
    /// <summary>Lists installed/connected queues without changing the default printer or queue settings.</summary>
    ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token);
    /// <summary>Reads validated actual paper, hard margins and resolution for a specific orientation.</summary>
    ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token);
}
