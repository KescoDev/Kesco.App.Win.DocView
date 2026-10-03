using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only message visibility boundary used by MessageBrowser; implementations must recheck the captured folder/document.</summary>
/// <remarks>Caller owns and awaits the task. Cancellation propagates to database I/O. No read marks, retries or notifications are produced.</remarks>
public interface IMessageReader
{
    /// <summary>Reads messages only after validating the specified viewer context; catalog-unaware adapters fail explicitly.</summary>
    Task<MessagePage?> ReadInContextAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken cancellationToken)
        => context is WorkDocumentContext work ? ReadAsync(work.Folder, documentId, page, cancellationToken)
        : throw new NotSupportedException("This message adapter does not support catalog reads.");
    /// <summary>Returns a bounded ordered page, or null when the document is no longer accessible in this work context.</summary>
    Task<MessagePage?> ReadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken);
}
