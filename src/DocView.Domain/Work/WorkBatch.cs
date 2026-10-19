namespace DocView.Domain;

/// <summary>Явное намерение пользователя одной папки для зафиксированных документов; отсутствие изменений сохраняет смешанную принадлежность.</summary>
public sealed record WorkFolderChange(WorkFolderKey Folder, bool Present);

/// <summary>Разрешённые документы и идентификаторы непрочитанных сообщений для подтверждения размещений и завершения работы.</summary>
public sealed record WorkBatchSnapshot(IReadOnlyList<DocumentWorkState> Documents, IReadOnlyList<int> UnreadDocumentIds);

/// <summary>Один атомарный запрос изменения принадлежности или завершения работы. EndWork удаляет все размещения зафиксированного разрешённого сотрудника; ReadMessages является явным согласием.</summary>
public sealed record WorkBatchRequest(int EmployeeId, IReadOnlyList<int> DocumentIds,
    IReadOnlyList<WorkFolderChange> Changes, bool EndWork = false, bool ReadMessages = false);

/// <summary>Подтверждённые количества принадлежностей; операция не удаляет архивные документы и файлы.</summary>
public sealed record WorkBatchReceipt(int Added, int Removed, int ReadDocuments)
{
    /// <summary>Наблюдаемые успешные переходы принадлежности после триггеров; границы транзакции поставщика здесь не предполагаются.</summary>
    public IReadOnlyList<WorkMembershipChange> Changes { get; init; } = [];
}

/// <summary>Одна изменённая принадлежность документа сотруднику и папке. Present — зафиксированное состояние, предыдущее противоположно ему.</summary>
/// <remarks>History restores logical placements, not row identities or incidental message read timestamps.</remarks>
public sealed record WorkMembershipChange(int DocumentId, WorkFolderKey Folder, bool Present);
