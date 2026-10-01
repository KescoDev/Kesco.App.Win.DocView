using DocView.Domain;

namespace DocView.Application;

/// <summary>Existing owner-scoped DocumentNode settings and authorized independent document reads.</summary>
/// <remarks>Reads have no initialization/repair side effects. A single write updates only the pinned list,
/// compares its exact captured value, and rechecks the acting login; unavailable IDs must survive unrelated edits.</remarks>
public interface IPinnedDocumentStore
{
    /// <summary>Returns existing settings, or null if the owner has not explicitly initialized them.</summary>
    Task<PinnedDocumentSettings?> ReadPinnedAsync(CancellationToken token);
    /// <summary>Reads only authorized captions for the bounded stored ID collection; missing IDs are not deleted.</summary>
    Task<IReadOnlyList<CatalogDocument>> ReadPinnedRowsAsync(PinnedDocumentSettings settings,CancellationToken token);
    /// <summary>Rechecks direct-link context on metadata reads; no organization/date fallback or work membership.</summary>
    Task<DocumentDetails?> ReadNodeDetailsAsync(DocumentNodeContext context,int documentId,CancellationToken token);
    /// <summary>CAS edit of the existing pinned field; no implicit settings initialization or retry.</summary>
    Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value,PinnedDocumentSettings expected,CancellationToken token);
}
