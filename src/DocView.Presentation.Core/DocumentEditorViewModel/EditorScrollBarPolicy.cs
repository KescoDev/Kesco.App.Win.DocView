using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Fit-mode bars decided from unobstructed panel bounds, never the previous scrollbar-dependent viewport.</summary>
public readonly record struct EditorScrollBarPolicy(bool? HorizontalVisible, bool? VerticalVisible)
{
    /// <summary>Null means automatic; fixed fit axes use deterministic visible/disabled bars.</summary>
    public static EditorScrollBarPolicy For(EditingPage page, EditorDisplayMode mode, EditorViewportMetrics panel)
    {
        if (mode is not (EditorDisplayMode.FitWidth or EditorDisplayMode.FitHeight or EditorDisplayMode.FitPage)) return new(null, null);
        var layout = EditorDisplayGeometry.For(page, mode, 1, panel);
        return mode switch
        {
            EditorDisplayMode.FitWidth => new(false, layout.Height > panel.Height + 0.01),
            EditorDisplayMode.FitHeight => new(layout.Width > panel.Width + 0.01, false),
            _ => new(false, false)
        };
    }
}
