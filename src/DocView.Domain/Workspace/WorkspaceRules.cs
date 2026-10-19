namespace DocView.Domain;

/// <summary>Проверяет навигационные данные до построения дерева, предотвращая вложение разных владельцев, циклы и потерю папок.</summary>
/// <remarks>Used by the navigation use case; it does not replace provider-side authorization.</remarks>
public static class WorkspaceRules
{
    /// <summary>Проверяет уникальность идентификатора каждой папки и отсутствие циклов цепочки родителей в рабочей области видимого владельца.</summary>
    /// <exception cref="InvalidDataException">The snapshot cannot be represented without hiding or misattributing data.</exception>
    public static void Validate(ArchiveWorkspace workspace)
    {
        var employees = workspace.Employees.Select(x => x.Id).ToHashSet();
        if (employees.Count != workspace.Employees.Count || employees.Any(id => id <= 0)) throw new InvalidDataException("Invalid workspace identities.");
        var folders = new Dictionary<WorkFolderKey, WorkFolder>();
        foreach (var folder in workspace.Folders)
        {
            if (!folder.Key.FolderId.HasValue || !employees.Contains(folder.Key.EmployeeId) || !folders.TryAdd(folder.Key, folder))
                throw new InvalidDataException("Invalid folder ownership or duplicate identity.");
        }
        var counted = new HashSet<WorkFolderKey>();
        foreach (var count in workspace.Counters)
            if (!employees.Contains(count.Key.EmployeeId) || (count.Key.FolderId.HasValue && !folders.ContainsKey(count.Key)) ||
                !counted.Add(count.Key) || count.Total < 0 || count.Unread < 0 || count.Unread > count.Total)
                throw new InvalidDataException("Invalid folder counters.");
        var validated = new HashSet<WorkFolderKey>();
        foreach (var folder in workspace.Folders)
        {
            var path = new HashSet<WorkFolderKey>();
            var current = folder;
            while (!validated.Contains(current.Key))
            {
                if (!path.Add(current.Key)) throw new InvalidDataException("Folder hierarchy contains a cycle.");
                if (current.ParentId is null) break;
                if (!folders.TryGetValue(new WorkFolderKey(current.Key.EmployeeId, current.ParentId), out var parent))
                    throw new InvalidDataException("Folder parent is absent from its owner's workspace.");
                current = parent;
            }
            validated.UnionWith(path);
        }
    }
}
