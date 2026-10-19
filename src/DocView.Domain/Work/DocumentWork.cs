namespace DocView.Domain;

/// <summary>Одна принадлежность документа рабочему списку; корень обозначается null в идентификаторе папки, а не совокупностью потомков.</summary>
public sealed record WorkPlacement(int WorkItemId, WorkFolderKey Folder);

/// <summary>Разрешённый поиск документа и размещений его текущего сотрудника; чтение не отмечает сообщения прочитанными.</summary>
public sealed record DocumentWorkState(int DocumentId, string Title, int EmployeeId, IReadOnlyList<WorkPlacement> Placements);

/// <summary>Зафиксированный результат добавления; Created=false означает сохранение существующей принадлежности без новой вставки.</summary>
/// <remarks>Retain WorkItemId for future work-history reconciliation; never infer that an existing row belongs to this operation.</remarks>
public sealed record WorkPlacementReceipt(int DocumentId, WorkPlacement Placement, bool Created);
