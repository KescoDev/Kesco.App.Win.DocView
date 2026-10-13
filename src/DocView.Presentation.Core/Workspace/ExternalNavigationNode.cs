using DocView.Application;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>A common-tree entry to an independently owned external source; never an archive/work authority.</summary>
public sealed record ExternalNavigationNode(LegacyWorkspaceContext Kind, string Caption, string AutomationId) : INotifyPropertyChanged
{
    public string Caption { get; private set; } = Caption;
    public void Rename(string caption)
    {
        if (Caption == caption) return;
        Caption = caption;
        PropertyChanged?.Invoke(this, new(nameof(Caption)));
    }
    /// <summary>Metadata discovered by an explicit source read; expansion performs no I/O.</summary>
    public IEnumerable<LocalFileNavigationNode> Children => DirectoryNode is { } node ? node.Children : [];
    public LocalFileNavigationNode? DirectoryNode { get; private set; }
    public string? ScannerPath { get; init; }
    public bool Complete { get; private set; }
    public void MarkIncomplete() { Complete = false; PropertyChanged?.Invoke(this,new(nameof(Complete))); }
    public void InstallDirectory(LocalFileNavigationNode directory, bool complete)
    {
        if (DirectoryNode is not null) DirectoryNode.PropertyChanged -= DirectoryChanged;
        DirectoryNode = directory; Complete = complete; directory.PropertyChanged += DirectoryChanged;
        PropertyChanged?.Invoke(this, new(null));
    }
    private void DirectoryChanged(object? sender, PropertyChangedEventArgs args) => PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>External sources have no fabricated work-message unread state.</summary>
    public bool HasUnread => false;
    /// <summary>No eager expansion of remote folders.</summary>
    public bool IsExpanded { get; set; }
    /// <summary>Main retains the actual archive selection while the independent external view is active.</summary>
    public bool IsSelected => DirectoryNode?.IsSelected == true;
}
