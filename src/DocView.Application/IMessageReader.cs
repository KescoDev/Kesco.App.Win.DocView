using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only message visibility boundary used by MessageBrowser; implementations must recheck the captured folder/document.</summary>
/// <remarks>Caller owns and awaits the task. Cancellation propagates to database I/O. No read marks, retries or notifications are produced.</remarks>
public interface IMessageReader
{
    /// <summary>Returns a bounded ordered page, or null when the document is no longer accessible in this work context.</summary>
    Task<MessagePage?> ReadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken);
}
