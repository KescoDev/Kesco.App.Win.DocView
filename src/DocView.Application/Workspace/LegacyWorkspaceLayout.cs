namespace DocView.Application;

/// <summary>Explicit non-sensitive legacy HKCU layout values; raw registry objects never reach presentation.</summary>
public sealed record LegacyWorkspaceLayout(double? MessagePlacement, bool? MessagesVisible,
    double? TreeHeight, double? SideMessageWidth, double? LeftPanelWidth, double? WindowWidth,
    double? SubWindowMessagePlacement = null, bool? SubWindowMessagesVisible = null, bool? ShowPagesPanel = null)
{
    /// <summary>Known original local layout keys; absent values keep source defaults.</summary>
    public bool? LoadMessagesFirst { get; init; }
    /// <summary>Original main ShowWebPanel preference only; no web address is imported.</summary>
    public bool? ShowWebPanel { get; init; }
    /// <summary>Original TIFF toolbar preference, not a persisted annotation display filter.</summary>
    public bool? ShowNoteBar { get; init; }
    /// <summary>Known original recipient preference, unrelated to authorization.</summary>
    public bool? PersonMessage { get; init; }
    /// <summary>Known original CatchScan barcode option; importing it starts no receiver.</summary>
    public bool? CatchBarcode { get; init; }
    /// <summary>Original General.MaxSearchResults; invalid values preserve the source default 500.</summary>
    public int? MaximumSearchResults { get; init; }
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
            SubWindowMessagePlacement = SubWindowMessagesVisible is not false && SubWindowMessagePlacement is { } sub && sub == Math.Truncate(sub)
                ? (int)Valid(sub,defaults.SubWindowMessagePlacement,0,2) : defaults.SubWindowMessagePlacement,
            MessagesVisible = MessagesVisible ?? defaults.MessagesVisible,
            ShowPagesPanel = ShowPagesPanel ?? defaults.ShowPagesPanel,
            LoadMessagesFirst = LoadMessagesFirst ?? defaults.LoadMessagesFirst,
            ShowWebPanel = ShowWebPanel ?? defaults.ShowWebPanel,
            ShowNoteBar = ShowNoteBar ?? defaults.ShowNoteBar,
            PersonMessage = PersonMessage ?? defaults.PersonMessage,
            CatchBarcode = CatchBarcode ?? defaults.CatchBarcode,
            MaximumSearchResults = MaximumSearchResults is >0 ? MaximumSearchResults.Value : defaults.MaximumSearchResults,
            TreeHeight = Valid(TreeHeight,defaults.TreeHeight,40,2000),
            SideMessageWidth = Valid(SideMessageWidth,defaults.SideMessageWidth,80,3000),
            LeftFraction = Valid(ratio,defaults.LeftFraction,.1,.75)
        };
        var result = new WorkspaceDisplayPreferences(value, []); result.Validate(); return result;
    }
}
