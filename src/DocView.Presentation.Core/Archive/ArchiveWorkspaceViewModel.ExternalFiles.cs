using System.Collections.ObjectModel;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Visible filesystem navigation identity only; it grants no archive/SQL authority.</summary>
public sealed class LocalFileNavigationNode(string fullPath, bool directory) : INotifyPropertyChanged
{
    /// <summary>Normalized directory/file identity; no archive access is granted.</summary>
    public string FullPath { get; } = fullPath;
    /// <summary>Whether the node groups explicitly opened files.</summary>
    public bool IsDirectory { get; } = directory;
    /// <summary>Legacy-shaped directory path or leaf filename.</summary>
    public string Caption => IsDirectory ? FullPath : Path.GetFileName(FullPath);
    /// <summary>Stable automation role.</summary>
    public string AutomationId => IsDirectory ? "External.FileDirectory" : "External.File";
    /// <summary>Opened file leaves, never an eager disk scan.</summary>
    public ObservableCollection<LocalFileNavigationNode> Children { get; } = [];
    /// <summary>Filesystem roots initially expose the selected file.</summary>
    public bool IsExpanded { get; set; } = true;
    private bool selected;
    /// <summary>Selection of the currently displayed file.</summary>
    public bool IsSelected { get => selected; set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class ArchiveWorkspaceViewModel
{
    private readonly List<LocalFileNavigationNode> fileRoots = [];
    /// <summary>Local navigation has neither a Work selection nor an archive read context.</summary>
    public bool IsExternalFile { get; private set; }
    /// <summary>Checks capacity before the current editing owner is asked to leave.</summary>
    public void ValidateExternalFileNavigation(string path)
    {
        if (closed || !Path.IsPathFullyQualified(path)) throw new InvalidOperationException("External file context unavailable.");
        path = Path.GetFullPath(path);
        if (!fileRoots.SelectMany(n => n.Children).Any(n => string.Equals(n.FullPath, path, StringComparison.OrdinalIgnoreCase))
            && fileRoots.Sum(n => n.Children.Count) >= 32)
            throw new InvalidOperationException("External file navigation capacity reached.");
    }
    /// <summary>Adds/reuses an explicitly opened file's directory and selects its leaf without fabricating a document.</summary>
    public LocalFileNavigationNode ShowExternalFile(string path)
    {
        ValidateExternalFileNavigation(path);
        path = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("File directory required.");
        var existing = fileRoots.SelectMany(n => n.Children).FirstOrDefault(n => string.Equals(n.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            if (fileRoots.Sum(n => n.Children.Count) >= 32) throw new InvalidOperationException("External file navigation capacity reached.");
            var root = fileRoots.FirstOrDefault(n => string.Equals(n.FullPath, directory, StringComparison.OrdinalIgnoreCase));
            if (root is null) { root = new(directory, true); fileRoots.Add(root); }
            existing = new(path, false); root.Children.Add(existing); workRoots = null;
        }
        IsExternalFile = true; IsShared = false; IsSearch = false; IsCatalog = false;
        work.DeactivateReadContext(); Catalog.Cancel(); Search?.Cancel(); Shared?.Cancel();
        selectionRevision++; selection.Clear(); Documents = []; selectionError = ""; HasDocumentLinks = false; linkCapability.Cancel();
        foreach (var node in fileRoots.SelectMany(n => n.Children)) node.IsSelected = ReferenceEquals(existing, node);
        Publish(); return existing;
    }
    /// <summary>Preserves connected filesystem roots while returning visual selection to the archive.</summary>
    public void ClearExternalFileSelection()
    { foreach (var node in fileRoots.SelectMany(n => n.Children)) node.IsSelected = false; }
    /// <summary>Opened files in the same directory; metadata only, no synchronous directory scan.</summary>
    public IReadOnlyList<LocalFileNavigationNode> ExternalFilesInDirectory(string path) => fileRoots
        .FirstOrDefault(n => string.Equals(n.FullPath, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))?.Children.ToArray() ?? [];
}
