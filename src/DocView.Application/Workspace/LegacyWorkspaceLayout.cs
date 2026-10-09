namespace DocView.Application;

/// <summary>Explicit non-sensitive legacy HKCU layout values; raw registry objects never reach presentation.</summary>
public sealed record LegacyWorkspaceLayout(double? MessagePlacement, bool? MessagesVisible,
    double? TreeHeight, double? SideMessageWidth, double? LeftPanelWidth, double? WindowWidth)
{
    /// <summary>Imports individually valid values; pixel splitter distances without their total are deliberately excluded.</summary>
    public WorkspaceDisplayPreferences Import()
    {
        var defaults = WorkspaceDisplayPreferences.Default.Layout;
        static double Valid(double? value,double fallback,double min,double max) =>
            value is { } number && double.IsFinite(number) && number >= min && number <= max ? number : fallback;
        double ratio = WindowWidth is > 0 && LeftPanelWidth is { } width ? width / WindowWidth.Value : defaults.LeftFraction;
        var value = defaults with
        {
            MessagePlacement = MessagePlacement is { } placement && placement == Math.Truncate(placement) ? (int)Valid(placement,defaults.MessagePlacement,0,2) : defaults.MessagePlacement,
            MessagesVisible = MessagesVisible ?? defaults.MessagesVisible,
            TreeHeight = Valid(TreeHeight,defaults.TreeHeight,40,2000),
            SideMessageWidth = Valid(SideMessageWidth,defaults.SideMessageWidth,80,3000),
            LeftFraction = Valid(ratio,defaults.LeftFraction,.1,.75)
        };
        var result = new WorkspaceDisplayPreferences(value, []); result.Validate(); return result;
    }
}
