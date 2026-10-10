using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Window-local per-page zoom/scroll state; it stores no pixels and never changes content/history.</summary>
public sealed partial class DocumentEditorViewModel
{
    private readonly Dictionary<Guid, DisplayState> pageDisplays = [];
    private EditorViewportMetrics? displayMetrics;
    private DisplayState displayState = new(EditorDisplayMode.FitWidth, 1, 0, 0);
    /// <summary>Legacy initial fit-width mode or the selected page's remembered choice.</summary>
    public EditorDisplayMode DisplayMode => displayState.Mode;
    /// <summary>Explicit percentage scale; fit modes calculate their current scale from viewport/native metadata.</summary>
    public double DisplayScale => displayState.Scale;
    /// <summary>Recorded logical scroll offset; actual View offsets may be clamped by its viewport on resize.</summary>
    public double DisplayScrollX => displayState.X;
    /// <summary>Recorded vertical logical scroll offset, without a native/pixel cache or Domain mutation.</summary>
    public double DisplayScrollY => displayState.Y;
    /// <summary>Current-authorized pure layout, or null until measured/available; no native decode occurs in the getter.</summary>
    public EditorDisplayLayout? DisplayLayout
    {
        get
        {
            if (displayMetrics is not { } metrics || ActivePage is not { IsIncluded: true } page ||
                State is not { } state || !IsCurrentPageIntent(page.Id, state.Graph.Revision)) return null;
            try { return EditorDisplayGeometry.For(page, DisplayMode, DisplayScale, metrics); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException) { return null; }
        }
    }
    /// <summary>Safe layout refusal; the View offers another fit mode rather than exposing platform/native exception text.</summary>
    public string DisplayError => displayMetrics is not null && ActivePage is { IsIncluded: true } page && State is { } state &&
        IsCurrentPageIntent(page.Id, state.Graph.Revision) && DisplayLayout is null
        ? "Не удалось рассчитать масштаб страницы. Выберите другой режим отображения." : "";
    /// <summary>Physical sizing requires independent source and measured monitor densities; logical DPI never substitutes for them.</summary>
    public bool CanDisplayPhysicalSize => ActivePage is { Geometry.DpiX: not null, Geometry.DpiY: not null } &&
        displayMetrics is { PhysicalPixelsPerInchX: not null, PhysicalPixelsPerInchY: not null };
    /// <summary>Observed mode choice, carrying EditorDisplayMode as parameter; unavailable physical mode stays disabled.</summary>
    public AsyncUiCommand DisplayModeCommand { get; private set; } = null!;
    /// <summary>Observed explicit custom scale choice, carrying a double factor in the safe legacy range.</summary>
    public AsyncUiCommand DisplayScaleCommand { get; private set; } = null!;
    /// <summary>Legacy 1.1 zoom-in step centred on the currently visible page area.</summary>
    public AsyncUiCommand ZoomInCommand { get; private set; } = null!;
    /// <summary>Legacy /1.1 zoom-out step with safe lower bound, centred without changing document geometry.</summary>
    public AsyncUiCommand ZoomOutCommand { get; private set; } = null!;
    /// <summary>Source FitToSelection with a captured source/page/revision intent; changes only this window's display.</summary>
    public AsyncUiCommand FitSelectionCommand { get; private set; } = null!;

    /// <summary>Accepts measured platform metrics only; same measurements do not cause PropertyChanged/render loops.</summary>
    public void SetDisplayMetrics(EditorViewportMetrics metrics)
    {
        metrics.Validate(); if (IsClosed || displayMetrics == metrics) return;
        displayMetrics = metrics; Changed();
    }
    /// <summary>Records actual finite logical View offsets; no scroll handler runs image processing or saves content.</summary>
    public void RecordDisplayScroll(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || y < 0) throw new ArgumentException("Invalid display scroll.");
        if (IsClosed || resolving || displayState.X == x && displayState.Y == y) return;
        displayState = displayState with { X = x, Y = y };
    }
    private void InitializeDisplayCommands()
    {
        FitSelectionCommand = LocalCommand(_ => CanNavigate, parameter => parameter is EditorCropIntent capture &&
            displayMetrics is not null && ActivePage is { IsIncluded: true } page && page.Id == capture.Page &&
            IsCurrentPageIntent(capture.Page, capture.Revision) && page.Geometry.AllowsCrop(capture.SourceBounds) &&
            capture.SourceBounds.Intersect(page.Crop) == capture.SourceBounds, parameter =>
        {
            var result = EditorDisplayGeometry.FitSelection(ActivePage!, ((EditorCropIntent)parameter!).SourceBounds, displayMetrics!.Value);
            displayState = new(EditorDisplayMode.PixelPercent, result.Scale, result.ScrollX, result.ScrollY); Changed();
        });
        DisplayModeCommand = LocalCommand(_ => CanNavigate, parameter => parameter is EditorDisplayMode mode && Enum.IsDefined(mode) &&
            (mode != EditorDisplayMode.PhysicalSize || CanDisplayPhysicalSize), parameter =>
        { displayState = displayState with { Mode = (EditorDisplayMode)parameter!, X = 0, Y = 0 }; Changed(); });
        DisplayScaleCommand = LocalCommand(_ => CanNavigate, parameter => parameter is double scale && double.IsFinite(scale) &&
            scale >= EditorDisplayGeometry.MinimumScale && scale <= EditorDisplayGeometry.MaximumScale,
            parameter => ZoomTo((double)parameter!));
        ZoomInCommand = LocalCommand(_ => CanNavigate, _ => DisplayLayout is not null,
            _ => ZoomTo(Math.Clamp(DisplayLayout!.PixelScaleX * 1.1, EditorDisplayGeometry.MinimumScale, EditorDisplayGeometry.MaximumScale)));
        ZoomOutCommand = LocalCommand(_ => CanNavigate, _ => DisplayLayout is not null,
            _ => ZoomTo(Math.Clamp(DisplayLayout!.PixelScaleX / 1.1, EditorDisplayGeometry.MinimumScale, EditorDisplayGeometry.MaximumScale)));
    }
    /// <summary>Keeps the viewport centre's relative page location when switching from a fit/physical mode to an explicit scale.</summary>
    private void ZoomTo(double scale)
    {
        var old = DisplayLayout; var metrics = displayMetrics;
        displayState = displayState with { Mode = EditorDisplayMode.PixelPercent, Scale = scale };
        if (old is not null && metrics is { } viewport && DisplayLayout is { } next)
        {
            double x = (displayState.X + viewport.Width / 2) / old.Width * next.Width - viewport.Width / 2;
            double y = (displayState.Y + viewport.Height / 2) / old.Height * next.Height - viewport.Height / 2;
            displayState = displayState with
            {
                X = Math.Clamp(x, 0, Math.Max(0, next.Width - viewport.Width)),
                Y = Math.Clamp(y, 0, Math.Max(0, next.Height - viewport.Height))
            };
        }
        Changed();
    }
    /// <summary>Remembers only visited current-graph IDs; removed import identities do not accumulate beyond the graph page cap.</summary>
    private void DisplaySelectionChanged(Guid? previous, Guid? next, bool graphChanged = false)
    {
        if (graphChanged && projection is { } graph)
            foreach (var id in pageDisplays.Keys.Where(id => !graph.Indices.ContainsKey(id)).ToArray()) pageDisplays.Remove(id);
        if (previous == next) return;
        if (previous is { } old && projection?.Indices.ContainsKey(old) == true) pageDisplays[old] = displayState;
        displayState = next is { } current && pageDisplays.TryGetValue(current, out var remembered)
            ? remembered : new(EditorDisplayMode.FitWidth, 1, 0, 0);
    }
    /// <summary>Small portable view metadata; the current page graph bounds retained identities, and disposal owns all references.</summary>
    private sealed record DisplayState(EditorDisplayMode Mode, double Scale, double X, double Y);
}
