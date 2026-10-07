using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>One bounded metadata page for the standalone target chooser, without decoded pages or file authority.</summary>
public sealed record DocumentSaveTargetPage(ImmutableArray<DocumentPropertySnapshot> Documents, int Offset, bool HasMore);

/// <summary>Current catalog metadata port used by the standalone target chooser; providers retain authorization responsibility.</summary>
/// <remarks>Calls are finite, cancellable reads. A chosen caption/ID or list row never grants save or deletion
/// authority; acceptance and mutation independently reread full origin/property/image/main facts.</remarks>
public interface IDocumentSaveTargetCatalog
{
    /// <summary>Reads at most32 document rows at the requested offset, without loading their image lists or bytes.</summary>
    Task<DocumentSaveTargetPage> ReadPageAsync(DocumentReadContext origin, int offset, CancellationToken token);
    /// <summary>Reads full current facts only for the selected document, without decoding its images.</summary>
    Task<DocumentMergeFacts?> ReadTargetAsync(DocumentReadContext origin, int documentId, CancellationToken token);
}

/// <summary>Exact selected document/image snapshot; a caller must recheck it before opening or modifying current content.</summary>
/// <remarks>Owned by the standalone desktop selection state, separate from the one unresolved operation handle.
/// It has no paths, output leases, provider tokens or guessed originating save receipt.</remarks>
public sealed record DocumentSaveTargetSelection(DocumentMergeFacts Facts, int ImageId)
{
    /// <summary>Checks shape and membership; this does not establish present rights or provider authority.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Facts); Facts.Validate();
        if (ImageId <= 0 || !Facts.Images.Any(image => image.ImageId == ImageId))
            throw new ArgumentException("Selected image is absent from captured document.");
    }
    /// <summary>Keeps private requisites and snapshots out of accidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveTargetSelection);
}
