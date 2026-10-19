using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only source MenuList contract; each call authorizes the source scope and direct targets.</summary>
public interface IDocumentLinkTreeReader
{
    /// <summary>Checks the source toolbar capability without loading captions, groups or document content.</summary>
    Task<bool> HasDirectLinksAsync(DocumentReadContext context,int documentId,CancellationToken token);
    /// <summary>Reads one direction's direct group/leaf page; parent is null for root or an exact field/type group.</summary>
    /// <remarks>Owns all dependency resources; returns detached data. No recursive graph materialization or writes.</remarks>
    Task<DocumentLinkTreePage> ReadLinkTreeAsync(DocumentReadContext context,int documentId,CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent,DocumentLinkViewPreferences preferences,PageRequest page,CancellationToken token);
}
