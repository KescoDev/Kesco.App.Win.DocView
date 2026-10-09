using DocView.Domain;

namespace DocView.Application;

/// <summary>Original native exact-image read/admission/delete adapter; preflight is not a cross-client CAS.</summary>
public interface INativeImageDeletionRepository
{
    /// <summary>Current original visible property/image set, without resolving or deleting files.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Original main/signature/release-history restrictions and complete baseline recheck.</summary>
    Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token);
    /// <summary>One original unqualified one-Int procedure call; failure/cancellation may follow committed effects.</summary>
    Task DeleteAsync(int imageId, CancellationToken token);
}

/// <summary>Scalar envelope in the existing private save journal; no plaintext document metadata or replay command.</summary>
public sealed record NativeImageDeletionEntry(Guid OperationId, long Revision, int ActorId, int DocumentId, int ImageId,
    string BeforeFingerprint, string ProtectedState, string Phase, string RecordKind = "NativeImageDeletion.v1")
{
    /// <summary>Rejects contradictory/unbounded scalar identity and opaque payload shape.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Revision < 0 || ActorId <= 0 || DocumentId <= 0 || ImageId <= 0 ||
            BeforeFingerprint is null || BeforeFingerprint.Length != 64 || !BeforeFingerprint.All(char.IsAsciiHexDigit) ||
            !DocumentSaveAcquisitionCorrelation.ValidEnvelope(ProtectedState) || ProtectedState is null ||
            Phase is not ("Accepted" or "DispatchIntent" or "Confirmed" or "Aborted") || RecordKind != "NativeImageDeletion.v1")
            throw new InvalidDataException("Invalid native image deletion journal envelope.");
    }
    /// <summary>Keeps protected metadata and fingerprints out of diagnostics.</summary>
    public override string ToString() => nameof(NativeImageDeletionEntry);
}

/// <summary>Additive image-deletion records using the established journal worker, scope, lock and conditional storage.</summary>
public interface INativeImageDeletionJournal
{
    /// <summary>Only this exact historical operation, without rereading/deleting current archive content.</summary>
    Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid operationId, CancellationToken token);
    /// <summary>Durable forward-only barrier or exact encrypted receipt; never a second journal protocol.</summary>
    Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expectedRevision, CancellationToken token);
}
