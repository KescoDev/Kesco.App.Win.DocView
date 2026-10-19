using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only archive port used by browsing use cases; providers enforce the current principal's visibility on every call.</summary>
/// <remarks>
/// Implementations own/dispose their connections/readers. Returned immutable models contain no live resources.
/// Calls may overlap; implementations must isolate request state, honor cancellation and set dependency timeouts.
/// No method marks documents read, subscribes notifications or starts archive replication.
/// </remarks>
public interface IArchiveReader
{
    /// <summary>Returns workspaces granted by the authenticated source, never by an employee ID from the UI.</summary>
    Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken);
    /// <summary>Returns a bounded ordered page from a visible folder; unauthorized identities disclose no documents.</summary>
    Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken);
    /// <summary>Returns metadata only while the document remains visible in this folder; missing/revoked access returns null.</summary>
    Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken);
}
