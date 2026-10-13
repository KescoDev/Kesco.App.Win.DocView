using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Visible filesystem navigation identity only; it grants no archive/SQL authority.</summary>
public sealed class LocalFileNavigationNode(string fullPath, bool directory, bool root = false) : INotifyPropertyChanged
{
    /// <summary>Normalized directory/file identity; no archive access is granted.</summary>
    public string FullPath { get; } = fullPath;
    /// <summary>Whether the node groups explicitly opened files.</summary>
    public bool IsDirectory { get; } = directory;
    private IncomingFile? file;
    public IncomingFile? File { get => file; set { if (file == value) return; file = value; PropertyChanged?.Invoke(this, new(null)); } }
    // Semantic main-list adapter: source dates remain file/scanner dates, with absent archive fields neutral.
    public bool? IsRead => null;
    public string Title => Caption;
    public string? TypeName => IsDirectory ? null : Path.GetExtension(FullPath).TrimStart('.').ToUpperInvariant();
    public string? Number => null;
    public DateTime? DocumentDate => File?.DisplayDate;
    public DateTime? FileChangedDate => File?.LastWriteUtc.ToLocalTime();
    public DateTime? MessageAt => null;
    public string? AccountingMarks => null;
    public string? Description => File?.Description;
    public int? DocumentId => null;
    public string? DisplayCaption { get; init; }
    /// <summary>Legacy-shaped directory path or leaf filename.</summary>
    public string Caption => DisplayCaption ?? (root ? FullPath : Path.GetFileName(FullPath));
    /// <summary>Stable automation role.</summary>
    public string AutomationId => IsDirectory ? "External.FileDirectory" : "External.File";
    /// <summary>Opened file leaves, never an eager disk scan.</summary>
    public ObservableCollection<LocalFileNavigationNode> Children { get; } = [];
    /// <summary>Files belong to the main list; only directories appear in the navigation tree.</summary>
    public ObservableCollection<LocalFileNavigationNode> Files { get; } = [];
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
    /// <summary>Stable tree/list identities for the selected directory, without additional source reads.</summary>
    public IReadOnlyList<LocalFileNavigationNode> ExternalEntriesInDirectory(string path) => FileNodes()
        .FirstOrDefault(node => node.IsDirectory && string.Equals(node.FullPath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) is { } directory
        ? directory.Children.Concat(directory.Files).ToArray() : [];
    private readonly List<LocalFileNavigationNode> fileRoots = [];
    /// <summary>Local navigation has neither a Work selection nor an archive read context.</summary>
    public bool IsExternalFile { get; private set; }
    /// <summary>Checks capacity before the current editing owner is asked to leave.</summary>
    public void ValidateExternalFileNavigation(string path)
    {
        if (closed || !Path.IsPathFullyQualified(path)) throw new InvalidOperationException("External file context unavailable.");
        path = Path.GetFullPath(path);
    }
    /// <summary>Adds/reuses an explicitly opened file's directory and selects its leaf without fabricating a document.</summary>
    public LocalFileNavigationNode ShowExternalFile(string path)
    {
        ValidateExternalFileNavigation(path);
        path = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("File directory required.");
        var existing = FileNodes().FirstOrDefault(n => !n.IsDirectory && string.Equals(n.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            var root = FileNodes().FirstOrDefault(n => n.IsDirectory && string.Equals(n.FullPath, directory, StringComparison.OrdinalIgnoreCase));
            if (root is null) { root = new(directory, true, true); fileRoots.Add(root); }
            existing = new(path, false); root.Files.Add(existing); workRoots = null;
        }
        IsExternalFile = true; IsShared = false; IsSearch = false; IsCatalog = false;
        work.DeactivateReadContext(); Catalog.Cancel(); Search?.Cancel(); Shared?.Cancel();
        selectionRevision++; selection.Clear(); Documents = []; selectionError = ""; HasDocumentLinks = false; linkCapability.Cancel();
        foreach (var node in FileNodes()) node.IsSelected = ReferenceEquals(existing, node);
        var selectedFolder = FileNodes().First(node => node.IsDirectory && string.Equals(node.FullPath, directory, StringComparison.OrdinalIgnoreCase));
        selectedFolder.IsSelected = true;
        Publish(); return existing;
    }
    /// <summary>Preserves connected filesystem roots while returning visual selection to the archive.</summary>
    public void ClearExternalFileSelection()
    { foreach (var node in FileNodes()) node.IsSelected = false; }
    /// <summary>Disconnects one explicitly connected root. Never deletes a directory or its files.</summary>
    public void DisconnectExternalDirectory(LocalFileNavigationNode root)
    {
        if (closed || !fileRoots.Contains(root)) return;
        bool active = FileNodes().Any(node => node.IsSelected && (ReferenceEquals(node, root) ||
            node.FullPath.StartsWith(root.FullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        fileRoots.Remove(root); workRoots = null;
        if (active || fileRoots.Count == 0) IsExternalFile = false;
        Publish();
    }
    /// <summary>Opened files in the same directory; metadata only, no synchronous directory scan.</summary>
    public IReadOnlyList<LocalFileNavigationNode> ExternalFilesInDirectory(string path) => FileNodes()
        .FirstOrDefault(n => n.IsDirectory && string.Equals(n.FullPath, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))?.Files.ToArray() ?? [];
    public LocalFileNavigationNode ShowExternalDirectory(string path, IReadOnlyList<LocalFileNavigationNode> entries)
    {
        ValidateExternalFileNavigation(path);
        path = Path.GetFullPath(path);
        var root = FileNodes().FirstOrDefault(row => row.IsDirectory && string.Equals(row.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (root is null) { root = new(path, true, true); fileRoots.Add(root); workRoots = null; }
        var previous = root.Children.Concat(root.Files).ToDictionary(row => row.FullPath, StringComparer.OrdinalIgnoreCase);
        var reconciled = entries.Select(entry =>
        {
            if (!previous.TryGetValue(entry.FullPath, out var existing) || existing.IsDirectory != entry.IsDirectory) return entry;
            existing.File = entry.File; return existing;
        }).ToArray();
        // Scanner directories are an eager tree, independent of the selected folder's bounded file page.
        bool scannerDirectory = externalRoots.Where(node => node.Kind == LegacyWorkspaceContext.Scaner)
            .Any(node => node.DirectoryNode is { } scanner &&
                (string.Equals(path, scanner.FullPath, StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith(scanner.FullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        if (!scannerDirectory) ReconcileNodes(root.Children, reconciled.Where(entry => entry.IsDirectory).ToArray());
        ReconcileNodes(root.Files, reconciled.Where(entry => !entry.IsDirectory).ToArray());
        foreach (var node in FileNodes().Where(node => node.IsDirectory)) node.IsSelected = ReferenceEquals(node, root);
        IsExternalFile = true; IsShared = false; IsSearch = false; IsCatalog = false;
        work.DeactivateReadContext(); Catalog.Cancel(); Search?.Cancel(); Shared?.Cancel();
        selectionRevision++; selection.Clear(); Documents = []; selectionError = ""; HasDocumentLinks = false; linkCapability.Cancel();
        Publish(); return root;
    }
    private IEnumerable<LocalFileNavigationNode> FileNodes()
    {
        var pending = new Stack<LocalFileNavigationNode>(fileRoots.Concat(externalRoots.Where(node => node.DirectoryNode is not null).Select(node => node.DirectoryNode!)));
        var visited = new HashSet<LocalFileNavigationNode>();
        while (pending.TryPop(out var node))
        {
            if (!visited.Add(node)) continue;
            yield return node;
            foreach (var child in node.Children) pending.Push(child);
            foreach (var file in node.Files) pending.Push(file);
        }
    }
}
