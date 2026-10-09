using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Captured form continuation for an already committed native document; no current selection or save input.</summary>
/// <remarks>The native optional-action owner validates its completion receipt and actor before constructing this
/// handoff. The existing form services independently recheck current document/type/contract authority. Ownership
/// transfer and browser navigation are not evidence that the server persisted electronic data.</remarks>
public sealed record CommittedSaveFormHandoff
{
    /// <summary>Exact committed document, independent of later workspace navigation.</summary>
    public DocumentLinkScope Scope { get; }
    /// <summary>Requests the existing child-contract workflow rather than the document form editor.</summary>
    public bool IsChild { get; }

    /// <summary>Accepts actual validated native identities; exposes no save, replacement or artifact replay port.</summary>
    public CommittedSaveFormHandoff(DocumentSaveIdentities identities, bool isChild)
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate();
        Scope = new(new DocumentNodeContext(identities.DocumentId), identities.DocumentId);
        IsChild = isChild;
    }
}
