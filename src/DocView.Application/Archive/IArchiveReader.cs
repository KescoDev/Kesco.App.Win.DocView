using DocView.Domain;

namespace DocView.Application;

/// <summary>Интерфейс чтения архива для просмотра; поставщики при каждом вызове проверяют видимость для текущего пользователя.</summary>
/// <remarks>
/// Implementations own/dispose their connections/readers. Returned immutable models contain no live resources.
/// Calls may overlap; implementations must isolate request state, honor cancellation and set dependency timeouts.
/// No method marks documents read, subscribes notifications or starts archive replication.
/// </remarks>
public interface IArchiveReader
{
    /// <summary>Возвращает рабочие области, разрешённые подтверждённым источником, а не идентификатором сотрудника из интерфейса.</summary>
    Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken);
    /// <summary>Возвращает упорядоченную страницу ограниченного размера из видимой папки; неразрешённые идентификаторы не раскрывают документы.</summary>
    Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken);
    /// <summary>Возвращает метаданные, пока документ видим в папке; при отсутствии или отзыве доступа возвращает null.</summary>
    Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken);
}
