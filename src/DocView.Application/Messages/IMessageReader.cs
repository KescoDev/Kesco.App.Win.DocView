using DocView.Domain;

namespace DocView.Application;

/// <summary>Граница видимости сообщений только для чтения, используемая MessageBrowser; реализации перепроверяют зафиксированные папку и документ.</summary>
/// <remarks>Caller owns and awaits the task. Cancellation propagates to database I/O. No read marks, retries or notifications are produced.</remarks>
public interface IMessageReader
{
    /// <summary>Читает сообщения только после проверки указанного контекста просмотра; адаптеры без поддержки каталога явно отказывают.</summary>
    Task<MessagePage?> ReadInContextAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken cancellationToken)
        => context is WorkDocumentContext work ? ReadAsync(work.Folder, documentId, page, cancellationToken)
        : throw new NotSupportedException("This message adapter does not support catalog reads.");
    /// <summary>Возвращает ограниченную упорядоченную страницу либо null, если документ больше недоступен в этом рабочем контексте.</summary>
    Task<MessagePage?> ReadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken);
}
