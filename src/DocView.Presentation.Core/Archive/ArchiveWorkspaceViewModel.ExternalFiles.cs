using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Только видимый идентификатор файловой навигации; не предоставляет архивных или SQL-полномочий.</summary>
public sealed class LocalFileNavigationNode(string fullPath, bool directory, bool root = false) : INotifyPropertyChanged
{
    /// <summary>Нормализованный идентификатор каталога или файла без предоставления архивного доступа.</summary>
    public string FullPath { get; } = fullPath;
    /// <summary>Признак узла, объединяющего явно открытые файлы.</summary>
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
    /// <summary>Путь каталога или имя конечного файла в форме прежнего приложения.</summary>
    public string Caption => DisplayCaption ?? (root ? FullPath : Path.GetFileName(FullPath));
    /// <summary>Устойчивая роль автоматизации.</summary>
    public string AutomationId => IsDirectory ? "External.FileDirectory" : "External.File";
    /// <summary>Листья открытых файлов без предварительного сканирования диска.</summary>
    public ObservableCollection<LocalFileNavigationNode> Children { get; } = [];
    /// <summary>Файлы принадлежат основному списку; дерево навигации показывает только каталоги.</summary>
    public ObservableCollection<LocalFileNavigationNode> Files { get; } = [];
    /// <summary>Корни файловой системы изначально показывают выбранный файл.</summary>
    public bool IsExpanded { get; set; } = true;
    private bool selected;
    /// <summary>Выделение текущего показанного файла.</summary>
    public bool IsSelected { get => selected; set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class ArchiveWorkspaceViewModel
{
    /// <summary>Устойчивые идентификаторы дерева и списка выбранного каталога без дополнительных чтений источника.</summary>
    public IReadOnlyList<LocalFileNavigationNode> ExternalEntriesInDirectory(string path) => FileNodes()
        .FirstOrDefault(node => node.IsDirectory && string.Equals(node.FullPath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) is { } directory
        ? directory.Children.Concat(directory.Files).ToArray() : [];
    private readonly List<LocalFileNavigationNode> fileRoots = [];
    /// <summary>Локальная навигация не имеет выделения рабочей папки или архивного контекста чтения.</summary>
    public bool IsExternalFile { get; private set; }
    /// <summary>Проверяет вместимость до запроса выхода текущему владельцу редактирования.</summary>
    public void ValidateExternalFileNavigation(string path)
    {
        if (closed || !Path.IsPathFullyQualified(path)) throw new InvalidOperationException("External file context unavailable.");
        path = Path.GetFullPath(path);
    }
    /// <summary>Добавляет или повторно использует каталог явно открытого файла и выделяет лист без фиктивного документа.</summary>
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
    /// <summary>Сохраняет подключённые корни файловой системы при визуальном возврате выделения в архив.</summary>
    public void ClearExternalFileSelection()
    { foreach (var node in FileNodes()) node.IsSelected = false; }
    /// <summary>Отключает один явно подключённый корень; не удаляет каталог и файлы.</summary>
    public void DisconnectExternalDirectory(LocalFileNavigationNode root)
    {
        if (closed || !fileRoots.Contains(root)) return;
        bool active = FileNodes().Any(node => node.IsSelected && (ReferenceEquals(node, root) ||
            node.FullPath.StartsWith(root.FullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        fileRoots.Remove(root); workRoots = null;
        if (active || fileRoots.Count == 0) IsExternalFile = false;
        Publish();
    }
    /// <summary>Открытые файлы одного каталога: только метаданные без синхронного сканирования каталога.</summary>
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
        // Каталоги сканера образуют заранее загружаемое дерево независимо от ограниченной страницы файлов выбранной папки.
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
