using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorized counterparties for DocGrid's legacy SelectPersonFolder context submenu.</summary>
/// <remarks>The source document context is rechecked on every bounded page. This is not a global person
/// directory, does not alter document/person links, and returns no document contents.</remarks>
public interface IDocumentPeopleReader
{
    /// <summary>Reads unique document counterparties in caption/identity order under the captured read context.</summary>
    Task<LookupPage> ReadDocumentPeopleAsync(DocumentReadContext context,int documentId,PageRequest page,CancellationToken token);
}
