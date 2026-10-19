using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Полосы режима вписывания определяются по свободным границам панели, а не прежней области просмотра, зависимой от полос прокрутки.</summary>
public readonly record struct EditorScrollBarPolicy(bool? HorizontalVisible, bool? VerticalVisible)
{
    /// <summary>Null означает автоматический режим; фиксированные оси вписывания используют детерминированные видимые отключённые полосы.</summary>
    public static EditorScrollBarPolicy For(EditingPage page, EditorDisplayMode mode, EditorViewportMetrics panel)
    {
        if (mode is not (EditorDisplayMode.FitWidth or EditorDisplayMode.FitHeight or EditorDisplayMode.FitPage)) return new(null, null);
        var layout = EditorDisplayGeometry.For(page, mode, 1, panel);
        return For(mode, layout, panel);
    }
    /// <summary>Применяет те же правила к уже рассчитанной компоновке просмотра только для чтения.</summary>
    public static EditorScrollBarPolicy For(EditorDisplayMode mode, EditorDisplayLayout layout, EditorViewportMetrics panel)
    {
        return mode switch
        {
            EditorDisplayMode.FitWidth => new(false, layout.Height > panel.Height + 0.01),
            EditorDisplayMode.FitHeight => new(layout.Width > panel.Width + 0.01, false),
            EditorDisplayMode.FitPage => new(false, false),
            _ => new(null, null)
        };
    }
}
