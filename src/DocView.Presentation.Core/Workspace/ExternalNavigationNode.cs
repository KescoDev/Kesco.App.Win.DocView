using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>A common-tree entry to an independently owned external source; never an archive/work authority.</summary>
public sealed record ExternalNavigationNode(LegacyWorkspaceContext Kind, string Caption, string AutomationId)
{
    /// <summary>The lazy source is enumerated only after explicit opening.</summary>
    public IReadOnlyList<object> Children => [];
    /// <summary>External sources have no fabricated work-message unread state.</summary>
    public bool HasUnread => false;
    /// <summary>No eager expansion of remote folders.</summary>
    public bool IsExpanded { get; set; }
    /// <summary>Main retains the actual archive selection while the independent external view is active.</summary>
    public bool IsSelected => false;
}
