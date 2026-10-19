namespace DocView.Domain;

/// <summary>Прежнее намерение перетаскивания папки: обычное помещает под родителя, с Ctrl — перед другой папкой.</summary>
public enum FolderMoveKind
{
    /// <summary>Становится последним потомком назначения; неизменный некорневой родитель сохраняет порядок, перетаскивание в корень добавляет в конец.</summary>
    Into,
    /// <summary>Становится предыдущим соседом назначения, при необходимости под другим родителем.</summary>
    Before
}

/// <summary>Неизменное намерение перемещения собственной папки для контроллера, операции и поставщиков хранения.</summary>
/// <remarks>Identity rules are independent of storage. Providers additionally recheck rights, existence and ancestry under a transaction.</remarks>
public sealed record FolderMove(WorkFolderKey Source, WorkFolderKey Destination, FolderMoveKind Kind)
{
    /// <summary>Отклоняет корни, собственную цель, перенос другому владельцу и размещение папки перед корнем сотрудника.</summary>
    public bool HasValidIdentities => Source.FolderId.HasValue && Source != Destination &&
        Source.EmployeeId == Destination.EmployeeId && Enum.IsDefined(Kind) &&
        (Kind != FolderMoveKind.Before || Destination.FolderId.HasValue);
}
