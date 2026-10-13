using System.Collections.ObjectModel;
using DocView.Application;

namespace DocView.Presentation.Core;

public sealed partial class ArchiveWorkspaceViewModel
{
    /// <summary>Installs metadata beneath the existing Scanner identity without an extra UNC root or pixel work.</summary>
    public LocalFileNavigationNode InstallScannerTree(ExternalDirectoryTreeSnapshot snapshot, bool replaceRoot = true)
    {
        var entry = externalRoots.Single(node => node.Kind == LegacyWorkspaceContext.Scaner);
        if (!replaceRoot && (entry.DirectoryNode is not { } owner ||
            !string.Equals(snapshot.Root, owner.FullPath, StringComparison.OrdinalIgnoreCase) &&
            !snapshot.Root.StartsWith(owner.FullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Scanner subtree belongs to another source.");
        var existing = FileNodes().Where(node => node.IsDirectory).DistinctBy(node => node.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(node => node.FullPath, StringComparer.OrdinalIgnoreCase);
        LocalFileNavigationNode Directory(string path)
        {
            if (existing.TryGetValue(path, out var node)) return node;
            string actualRoot = replaceRoot ? snapshot.Root : entry.DirectoryNode!.FullPath;
            return existing[path] = new(path, true) { DisplayCaption = string.Equals(path, actualRoot, StringComparison.OrdinalIgnoreCase) ? "Сканер" : null };
        }
        var root = Directory(snapshot.Root);
        foreach (var directory in snapshot.Directories)
        {
            var node = Directory(directory.Path);
            ReconcileNodes(node.Children, directory.Directories.Select(Directory).OrderBy(child => child.Caption, StringComparer.OrdinalIgnoreCase).ToArray());
            if (!directory.FilesLoaded) continue;
            var oldFiles = node.Files.ToDictionary(file => file.FullPath, StringComparer.OrdinalIgnoreCase);
            ReconcileNodes(node.Files, directory.Files.Select(file =>
            {
                string path = Path.Combine(directory.Path, file.RelativeName);
                if (!oldFiles.TryGetValue(path, out var row)) row = new(path, false);
                row.File = file; return row;
            }).ToArray());
        }
        foreach (var path in snapshot.UnavailableDirectories) { var node = Directory(path); node.Children.Clear(); node.Files.Clear(); }
        entry.InstallDirectory(replaceRoot ? root : entry.DirectoryNode!, replaceRoot ? snapshot.Complete : entry.Complete && snapshot.Complete);
        if (fileRoots.RemoveAll(node => string.Equals(node.FullPath, snapshot.Root, StringComparison.OrdinalIgnoreCase)) != 0) workRoots = null;
        return root;
    }
    private static void ReconcileNodes(ObservableCollection<LocalFileNavigationNode> target, IReadOnlyList<LocalFileNavigationNode> next)
    {
        var retained = next.ToHashSet();
        for (int i = target.Count - 1; i >= 0; i--) if (!retained.Contains(target[i])) target.RemoveAt(i);
        for (int i = 0; i < next.Count; i++)
        {
            int position = target.IndexOf(next[i]);
            if (position < 0) target.Insert(i, next[i]); else if (position != i) target.Move(position, i);
        }
    }
}
