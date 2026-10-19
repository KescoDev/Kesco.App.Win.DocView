using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Временные размеры раскладки общего рабочего пространства; ручные настройки независимы от подгонки области просмотра.</summary>
/// <remarks>Used by UI composition after resize and message-placement changes. No preference writes, document loads,
/// timers or framework objects occur here. Minima reserve usable tree/list/message and image-control surfaces.
/// A viewport smaller than their combined minima cannot display every surface and is outside the main-window minimum.</remarks>
public sealed record WorkspaceViewportLayout(double TreeHeight, double ListMessageHeight, double SideMessageWidth, double BottomMessageHeight)
{
    /// <summary>Размещает фиксированные полосы вокруг оставшихся гибких поверхностей без изменения сохранённых размеров пользователя.</summary>
    /// <param name="preferred">Previously confirmed manual intent; this immutable snapshot remains unchanged.</param>
    /// <param name="width">Available body width in the UI framework's logical units.</param>
    /// <param name="height">Available body height after menus, toolbar and status.</param>
    /// <returns>Rendered fixed-track sizes; reapplying a larger viewport restores the original manual intent.</returns>
    public static WorkspaceViewportLayout Fit(WorkspaceLayoutPreference preferred, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(preferred);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Viewport must be finite and positive.");
        bool list = preferred.MessagesVisible && preferred.MessagePlacement == 0;
        bool side = preferred.MessagesVisible && preferred.MessagePlacement == 1;
        bool bottom = preferred.MessagesVisible && preferred.MessagePlacement == 2;
        double tree = Math.Clamp(preferred.TreeHeight, 40, Math.Max(40, height - 80 - (list ? 16 + 64 : 8)));
        return new(tree,
            list ? Math.Clamp(preferred.ListMessageHeight, 64, Math.Max(64, height - tree - 80 - 16)) : 0,
            side ? Math.Clamp(preferred.SideMessageWidth, 100, Math.Max(100, width - 100 - 100 - 16)) : 0,
            bottom ? Math.Clamp(preferred.BottomMessageHeight, 64, Math.Max(64, height - 160 - 8)) : 0);
    }
}
