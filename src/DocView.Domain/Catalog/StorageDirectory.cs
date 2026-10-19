namespace DocView.Domain;

/// <summary>Наблюдение справочника хранилищ только для чтения. HasChildren описывает справочник независимо от загруженных визуальных элементов.</summary>
public sealed record StorageDirectoryEntry(int Id, int? ParentId, string Caption, bool HasChildren);
/// <summary>Ограниченные непосредственные потомки в порядке поставщика; признак продолжения не означает загрузку потомков.</summary>
public sealed record StorageDirectoryPage(IReadOnlyList<StorageDirectoryEntry> Items, bool HasMore);
/// <summary>Один шаг пути от корня до листа и страница из 100 соседей для его отложенного показа.</summary>
public sealed record StorageDirectoryRouteStep(StorageDirectoryEntry Entry, int SiblingOffset);
