using DocView.Domain;

namespace DocView.Application;

/// <summary>Существующие настройки DocumentNode в области владельца и разрешённое независимое чтение документов.</summary>
/// <remarks>Reads have no initialization/repair side effects. A single write updates only the pinned list,
/// compares its exact captured value, and rechecks the acting login; unavailable IDs must survive unrelated edits.</remarks>
public interface IPinnedDocumentStore
{
    /// <summary>Возвращает существующие настройки либо null, если владелец ещё не инициализировал их явно.</summary>
    Task<PinnedDocumentSettings?> ReadPinnedAsync(CancellationToken token);
    /// <summary>Читает только разрешённые названия ограниченного сохранённого набора идентификаторов; отсутствующие идентификаторы не удаляет.</summary>
    Task<IReadOnlyList<CatalogDocument>> ReadPinnedRowsAsync(PinnedDocumentSettings settings,CancellationToken token);
    /// <summary>Повторно проверяет контекст прямой связи при чтении метаданных; не подставляет организацию, дату или принадлежность рабочему списку.</summary>
    Task<DocumentDetails?> ReadNodeDetailsAsync(DocumentNodeContext context,int documentId,CancellationToken token);
    /// <summary>Изменяет существующее поле закрепления с проверкой ожидаемого значения; не инициализирует настройки неявно и не повторяет попытку.</summary>
    Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value,PinnedDocumentSettings expected,CancellationToken token);
}
