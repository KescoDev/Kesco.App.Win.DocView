using DocView.Domain;

namespace DocView.Application;

/// <summary>Current server-selected archive scope, read under the exact Windows actor without file or SQL write authority.</summary>
/// <remarks>Only the SQL repository produces these private values. Infrastructure selects the configured local/network
/// root and verifies it in an owned worker; UI captions or arbitrary paths cannot create archive eligibility.</remarks>
public sealed record NativeDocumentSaveArchive(int ArchiveId, int ActorId, string Server, string LocalRoot,
    string NetworkRoot, bool LocalNetworkMatched)
{
    /// <summary>Prevents private configured locations from entering incidental diagnostics.</summary>
    public override string ToString() => nameof(NativeDocumentSaveArchive);
}

/// <summary>Authorized metadata for an exact observed saved identity; it is not physical-content confirmation.</summary>
public sealed record NativeDocumentSaveMetadata(NativeDocumentSaveArchive Archive, DocumentImageMetadata Image,
    int? MainImageId, DocumentPropertySnapshot Properties)
{
    /// <summary>Suppresses configured archive locations and image/document captions in incidental diagnostics.</summary>
    public override string ToString() => nameof(NativeDocumentSaveMetadata);
}

/// <summary>Original native B13 SQL boundary, separate from filesystem staging/verification and required follow-ups.</summary>
/// <remarks>Persistence uses DataAccess with finite deadlines and no outer transaction/retry/DDL. Failed RPC preserves
/// actual output observations as uncertainty. Unknown/lost IDs are never correlated by title, date or file size.</remarks>
public interface INativeDocumentSaveRepository
{
    /// <summary>Explicit save-entry discovery through the original RPC, which can dispatch preliminary replication.
    /// Never called by recovery/probes. Failure is not a read-only failure and must not trigger automatic retry.</summary>
    Task<IReadOnlyList<NativeDocumentSaveArchive>> DiscoverArchivesAsync(int actorId, CancellationToken token);
    /// <summary>Reads current actor and original local archive eligibility; never provisions a Net, role or share.</summary>
    Task<NativeDocumentSaveArchive?> ReadArchiveAsync(int archiveId, int actorId, CancellationToken token);
    /// <summary>Rereads rights, requisite and captured revision facts before staging and before one dispatch.</summary>
    Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token);
    /// <summary>Executes one original image RPC using an independently sealed stage's trusted basename.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, CancellationToken token);
    /// <summary>Compares the final native observation with exact durable coordinator intent before the sole RPC.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, DocumentSaveJournalEntry expected, CancellationToken token) => DispatchAsync(request, stage, ownedBasename, token);
    /// <summary>Reads only the journal's actual known IDs and current rights; no mutation or fabricated receipt.</summary>
    Task<NativeDocumentSaveMetadata?> ReadCommittedAsync(DocumentSaveJournalEntry entry, CancellationToken token);
}

/// <summary>Independent durable source evidence retained by the original save artifact owner, not an archive receipt.</summary>
public interface IDurableDocumentSaveArtifactVerifier
{
    /// <summary>Verifies the exact owned artifact after staging, including when the server already moved archive Temp.</summary>
    Task VerifyAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token);
}
