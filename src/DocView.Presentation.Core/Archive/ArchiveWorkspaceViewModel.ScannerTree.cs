using System.Collections.ObjectModel;
using DocView.Application;

namespace DocView.Presentation.Core;

public sealed partial class ArchiveWorkspaceViewModel
{
    public void ConfigureScannerRoots(IReadOnlyList<string> paths)
    {
        var normalized = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (closed || normalized.Length is < 1 or > 32) throw new InvalidOperationException("Invalid scanner roots.");
        var old = externalRoots.Where(node => node.Kind == LegacyWorkspaceContext.Scaner).ToArray();
        var nodes = normalized.Select((path,index) => old.FirstOrDefault(node => string.Equals(node.ScannerPath,path,StringComparison.OrdinalIgnoreCase)) ??
            new ExternalNavigationNode(LegacyWorkspaceContext.Scaner, ScannerCaption(path, index, normalized.Length),
                "External.Scaner." + index) { ScannerPath = path }).ToArray();
        for (int index = 0; index < nodes.Length; index++)
        {
            nodes[index].Rename(ScannerCaption(normalized[index], index, nodes.Length));
            // Настроенный корень является папкой ещё до завершения чтения каталога. Его выбор
            // не должен создавать второй корень UNC или перепривязывать IsSelected при допуске файла.
            if (nodes[index].DirectoryNode is null)
                nodes[index].InstallDirectory(new(normalized[index], true) { DisplayCaption = "Сканер" }, false);
        }
        var replacement = new List<ExternalNavigationNode>(); bool added = false;
        foreach (var node in externalRoots)
        {
            if (node.Kind != LegacyWorkspaceContext.Scaner) replacement.Add(node);
            else if (!added) { replacement.AddRange(nodes); added = true; }
        }
        if (!added) replacement.AddRange(nodes);
        externalRoots = replacement;
        workRoots = null; Publish();
    }
    private static string ScannerCaption(string path, int index, int count) => count == 1 ? "Сканер" :
        $"Сканер {index + 1} · {Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))}";
    /// <summary>Устанавливает метаданные под существующим идентификатором «Сканер» без дополнительного корня UNC или работы с пикселями.</summary>
    public LocalFileNavigationNode InstallScannerTree(ExternalDirectoryTreeSnapshot snapshot, bool replaceRoot = true)
    {
        var candidates = externalRoots.Where(node => node.Kind == LegacyWorkspaceContext.Scaner).ToArray();
        var entry = candidates.Where(node => node.ScannerPath is { } path &&
                (string.Equals(snapshot.Root,path,StringComparison.OrdinalIgnoreCase) ||
                 !replaceRoot && snapshot.Root.StartsWith(path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(node => node.ScannerPath!.Length).FirstOrDefault() ?? candidates.Single(node => node.ScannerPath is null);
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
