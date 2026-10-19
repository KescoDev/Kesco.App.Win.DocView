using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>The selected release operation; none of these rights implies either of the others.</summary>
public enum OutputTransport
{
    /// <summary>Save a finished file to a user-selected destination.</summary>
    Download,
    /// <summary>Attach output to a separately authorized mail request.</summary>
    Email,
    /// <summary>Prepare content for the separately configured print workflow.</summary>
    Print
}

/// <summary>Observed authorization or adapter support, evaluated separately for each transport.</summary>
/// <remarks>These facts are supplied by Application; their presence is not a release receipt.</remarks>
public readonly record struct OutputRights(bool Download, bool Email, bool Print)
{
    /// <summary>Evaluates only the requested operation, without aggregating unrelated permissions.</summary>
    public bool Allows(OutputTransport transport) => transport switch
    {
        OutputTransport.Download => Download,
        OutputTransport.Email => Email,
        OutputTransport.Print => Print,
        _ => false
    };
}

/// <summary>Provenance used by the local registration owner to obtain the appropriate rights.</summary>
public enum OutputLocalProvenance
{
    /// <summary>A file explicitly added to the selection, including mail attachments.</summary>
    FreeFile,
    /// <summary>A disk-image folder source; legacy gives this route all file rights.</summary>
    ImageFolder,
    /// <summary>A scanner source requiring unsaved-document rights.</summary>
    ScanFolder,
    /// <summary>A fax source requiring unsaved-document rights.</summary>
    FaxFolder
}

/// <summary>Path-free source identity; only the two sealed variants below are accepted by planning.</summary>
public abstract record OutputSource;

/// <summary>Real archive document/image identity; creation time or an image index is not a revision token.</summary>
public sealed record ArchiveOutputSource(int DocumentId, int ImageId) : OutputSource;

/// <summary>Client registration identity with no synthetic archive IDs; Application owns its artifact lease.</summary>
public sealed record LocalOutputSource(Guid RegistrationId, OutputLocalProvenance Provenance) : OutputSource;

/// <summary>One source-owner observation used both at capture and at a later plan review.</summary>
/// <param name="ItemId">Stable selection-slot identity, independent of UI index and logical filename.</param>
/// <param name="Source">Exact archive or registered local source, never a path.</param>
/// <param name="ContentVersion">Client-owned invalidation marker for the inspected source. Not a DB rowversion.</param>
/// <param name="EditingRevision">Captured editor version; zero is also used for an unchanged original-file request.</param>
/// <param name="Available">The owner still has a usable, visible source; this does not grant a transport right.</param>
/// <param name="Rights">Current independent authorization facts.</param>
/// <param name="SupportedTransports">Adapter support for this request's exact options, separate from authorization.</param>
public sealed record OutputItemFacts(Guid ItemId, OutputSource Source, Guid ContentVersion, long EditingRevision,
    bool Available, OutputRights Rights, OutputRights SupportedTransports);

/// <summary>Distinguishes paged PDF/TIFF intent from a registered local file copied without a fabricated page graph.</summary>
public enum OutputContentKind
{
    /// <summary>Existing editor page metadata and chosen PDF/TIFF format.</summary>
    Paged,
    /// <summary>Exact original local file; no page conversion or overlay intent.</summary>
    OriginalFile
}

/// <summary>Page membership semantics; both All and Selected preserve the current editor order.</summary>
public enum OutputPageChoice
{
    /// <summary>All included pages of the captured graph.</summary>
    All,
    /// <summary>An explicit set of included page IDs in that graph, projected in graph order.</summary>
    Selected,
    /// <summary>One explicit print fragment in native source coordinates.</summary>
    Fragment
}

/// <summary>One bounded source-space fragment; the view owner performs viewport/rotation mapping before capture.</summary>
public sealed record OutputFragment(Guid PageId, EditingRectangle Rectangle);

/// <summary>Inspected source page count used to reject out-of-range artifact references without opening a file.</summary>
public sealed record OutputArtifactFacts(Guid ArtifactId, int PageCount);

/// <summary>Raw user-facing strings and source-backed naming inputs, not an OS filename policy.</summary>
/// <param name="RawDisplayName">Exact source document display name, retained even when unsuitable as a filename.</param>
/// <param name="RawRequestedName">Exact custom input, including spaces/extensions; null/empty falls back to automatic.</param>
/// <param name="UseAutomaticName">Explicit automatic-name choice.</param>
/// <param name="AutomaticBaseName">Platform-projected automatic basename, before the nonmain image suffix.</param>
/// <param name="IsMainImage">Main images have no suffix even with a positive index.</param>
/// <param name="ImageIndex">Original nonmain image index; unrelated to the captured item order.</param>
/// <param name="OriginalExtension">Exact original extension without its leading dot, for original-file output.</param>
public sealed record OutputNameSelection(string RawDisplayName, string? RawRequestedName, bool UseAutomaticName,
    string AutomaticBaseName, bool IsMainImage, int ImageIndex, string OriginalExtension);

/// <summary>Detached immutable image/file draft; unchecked items remain explicit rather than being rights-filtered away.</summary>
/// <remarks>Paged requests borrow existing immutable editor metadata, not its mutable owner or native resources.
/// Original-file requests have no graph/artifact declarations/selected IDs/fragment. All arrays must be initialized.</remarks>
public sealed record OutputSelectionItem(OutputItemFacts CapturedFacts, bool IsSelected, OutputNameSelection Name,
    OutputContentKind ContentKind, DocumentEditingSnapshot? Editing, ImmutableArray<OutputArtifactFacts> Artifacts,
    OutputPageChoice PageChoice, ImmutableArray<Guid> SelectedPageIds, OutputFragment? Fragment = null);

/// <summary>One immutable UI capture in actual attachment order; later UI edits must create another value.</summary>
/// <remarks>Reason is raw input. Download requires a nontrivial trimmed reason, but planning never rewrites it.
/// Empty document output is refused; body-only email belongs to the separate mail workflow.</remarks>
public sealed record OutputSelection(OutputTransport Transport, string RawReason, ImmutableArray<OutputSelectionItem> Items);
