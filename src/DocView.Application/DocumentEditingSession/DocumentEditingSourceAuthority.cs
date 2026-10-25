using DocView.Domain;

namespace DocView.Application;

/// <summary>Current private-edit authority for a registered unarchived fax, distinct from archive metadata/write rights.</summary>
/// <remarks>Called before editor actions/render publication. Actual source descriptor/seal and acquisition
/// association are rechecked without copying; the session owns its immutable working lease independently.
/// Implementations own finite read deadlines. No SQL, archive stamp or saved-content authority is granted.</remarks>
public interface IFaxAcquisitionEditingAuthorityReader
{
    /// <summary>Checks original source/actor/namespace and current unassociated acquisition status.</summary>
    Task<DocumentEditingAvailability> RecheckEditingSourceAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token);
}

/// <summary>Session-bound authority; exactly one actual archive or acquisition capture accompanies the common page engine.</summary>
internal interface IDocumentEditingSourceAuthority
{
    Guid? LocalSourceId => null;
    /// <summary>Actual archived baseline, absent for acquisitions; never synthesized from private draft IDs.</summary>
    DocumentEditingAccess? ArchiveAccess { get; }
    /// <summary>Actual registered unarchived source, absent for archived sessions.</summary>
    AcquiredFaxDocumentSaveSource? Acquisition { get; }
    /// <summary>Returns current availability for this capture without changing graph/resource ownership.</summary>
    Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token);
    /// <summary>Nonmutating admission followed by a full fresh post-render/inspection recheck.</summary>
    Task<DocumentEditingAvailability> RecheckForPreviewAsync(CancellationToken token) => RecheckAsync(token);
    /// <summary>Fresh publication facts, with permissions read last after the native operation.</summary>
    Task<DocumentEditingAvailability> RecheckPreviewPublicationAsync(CancellationToken token) => RecheckAsync(token);
    Task<IReadOnlyDictionary<int,int>> ReadDisplayRotationsAsync(CancellationToken token) => Task.FromResult<IReadOnlyDictionary<int,int>>(new Dictionary<int,int>());
    /// <summary>Rotations of the captured physical source, without a new authority/catalog read.</summary>
    Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(IReadOnlyList<int> pages, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (ArchiveAccess is not null) throw new NotSupportedException("Archive rotation batch provider is required.");
        return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());
    }
}

/// <summary>Preserves original archive access/signature/full-revision checks for established B12/B13 sessions.</summary>
internal sealed class ArchivedEditingSourceAuthority(DocumentEditingAccess access, DocumentEditingAccessService authorization)
    : IDocumentEditingSourceAuthority
{
    public DocumentEditingAccess ArchiveAccess { get; private set; } = access ?? throw new ArgumentNullException(nameof(access));
    internal Task<DocumentEditingAccessCheck> ReadSavedReplacementAsync(DocumentSaveArtifact artifact, CancellationToken token)
        => authorization.ReadSavedReplacementAsync(ArchiveAccess, artifact, token);
    internal void AdoptSavedReplacement(DocumentEditingAccess current) => ArchiveAccess = current;
    internal Task<DocumentEditingAccessCheck> RecheckReviewedAsync(DocumentEditingAccess current, CancellationToken token)
        => authorization.RecheckAsync(current, token);
    public AcquiredFaxDocumentSaveSource? Acquisition => null;
    public Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(IReadOnlyList<int> pages, CancellationToken token)
        => authorization.ReadThumbnailRotationsAsync(ArchiveAccess, pages, token);
    public Task<IReadOnlyDictionary<int,int>> ReadDisplayRotationsAsync(CancellationToken token) => authorization.ReadDisplayRotationsAsync(ArchiveAccess,token);
    public async Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token) =>
        (await authorization.RecheckAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
    public async Task<DocumentEditingAvailability> RecheckForPreviewAsync(CancellationToken token) =>
        (await authorization.RecheckForPreviewAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
    public async Task<DocumentEditingAvailability> RecheckPreviewPublicationAsync(CancellationToken token) =>
        (await authorization.RecheckPreviewPublicationAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
}

/// <summary>Binds the common private page engine to a real fax source without archive ID/property substitutes.</summary>
internal sealed class FaxEditingSourceAuthority(AcquiredFaxDocumentSaveSource source, IFaxAcquisitionEditingAuthorityReader reader)
    : IDocumentEditingSourceAuthority
{
    public DocumentEditingAccess? ArchiveAccess => null;
    public AcquiredFaxDocumentSaveSource Acquisition { get; } = source ?? throw new ArgumentNullException(nameof(source));
    public async Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token)
    {
        var current = await reader.RecheckEditingSourceAsync(Acquisition, token).ConfigureAwait(false);
        if (!Enum.IsDefined(current)) throw new InvalidDataException("Invalid acquisition edit availability.");
        return current;
    }
}
